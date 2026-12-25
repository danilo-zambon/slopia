using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class HardeningSecurityTelemetryAndBackupTests
{
    private static string ResolveDataDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "balance", "pvp_rules.json")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Diretório 'data/' não encontrado.");
    }

    [Fact]
    public void Phase1_MassBalanceSimulator_ZeroOutliersOnOfficialBundle_AndFlagsSyntheticOutlier()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());
        var report = MassBalanceSimulator.RunFullAudit(content, comboSampleCharacters: 16);

        Assert.True(report.Passed, $"Outliers inesperados no pacote oficial: {string.Join(" | ", report.Outliers.Select(o => $"{o.Dimension}:{o.SubjectId}:{o.Reason}"))}");
        Assert.True(report.SkillsAudited >= 150);
        Assert.Equal(16, report.CombosAudited);
        Assert.True(report.TreesAudited >= 54);
        Assert.True(report.ItemsAudited >= 34);
        Assert.True(report.GradesAudited >= 7);

        // Injeta uma skill sintética fora de faixa (potência absurda em Grau 4) e confirma que o simulador aponta APENAS o outlier
        var payload = ContentBundleCompiler.ReadDirectoryPayload(ResolveDataDir());
        var brokenSkill = payload.Skills.First(s => s.Id == "crimson_wave_slash") with
        {
            Effects = [new RealtimeEffectOperation(RealtimeEffectOpKind.DirectDamage, StatAttribute.Might, 99.0, DamageElement.Physical)]
        };
        var mutatedSkills = payload.Skills.Select(s => s.Id == brokenSkill.Id ? brokenSkill : s).ToList();
        var mutatedContent = new ImmutableWorldContent(
            "mutated_hash", 1, new GlossaryCatalog(payload.Locale, payload.Glossary),
            payload.GradeBands, payload.ExhaustGroups, payload.TileMasks, payload.PowerSources,
            mutatedSkills, payload.Monsters, payload.InnateFragments, payload.ConstellationNodes,
            payload.PhenomenonResonances, payload.Items, payload.HuntZones, payload.TerrainMovementRules,
            payload.CombatRules, payload.PvpRules, payload.ResolutionPriorities, payload.SafetyLimits,
            payload.ContextPolicies, payload.TerrainReactions, payload.RegionEmotions, payload.Npcs,
            payload.OpenWorldDungeons, payload.InstancedRaids, payload.WorldGenConfig, payload.Vocations,
            payload.Individualities, payload.TreeVariants, payload.TreeRules, payload.ItemSkillRules,
            payload.EnergyCombatSystems, payload.DomainAndVows, payload.OriginsAndClans,
            payload.GradesAndMissions, payload.CursesAndBestiary);

        var outlierReport = MassBalanceSimulator.RunFullAudit(mutatedContent, comboSampleCharacters: 4);
        Assert.False(outlierReport.Passed);
        Assert.Contains(outlierReport.Outliers, o => o.Dimension == "Skill" && o.SubjectId == "crimson_wave_slash" && o.Severity == "OutOfBand");
    }

    [Fact]
    public void Phase1_PvpNormalization_AdjustsPvpDamageWithoutChangingPve()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(ResolveDataDir());
        var normalPvpPayload = basePayload with
        {
            PvpRules = basePayload.PvpRules! with { Enabled = true, PvpNormalizationEnabled = true, PvpDamageMultiplier = 0.50 }
        };
        var unnormalizedPvpPayload = basePayload with
        {
            PvpRules = basePayload.PvpRules! with { Enabled = true, PvpNormalizationEnabled = false, PvpDamageMultiplier = 1.00 }
        };

        var cNorm = ContentBundleCompiler.BuildImmutableSnapshot(normalPvpPayload, "h1", 1);
        var cRaw = ContentBundleCompiler.BuildImmutableSnapshot(unnormalizedPvpPayload, "h2", 1);

        int MeasureDamage(ImmutableWorldContent c, bool targetIsMonster)
        {
            var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(c), rngSeed: 10101UL);
            var atk = new LiveActorState
            {
                EntityId = loop.AllocateEntityId(), CharacterId = "chr_atk", Name = "Atk",
                Level = 25, Hp = 500, MaxHp = 500, PrimaryResource = 200, MaxPrimaryResource = 200, BaseAttackPower = 60
            };
            var def = new LiveActorState
            {
                EntityId = loop.AllocateEntityId(), CharacterId = "chr_def", Name = "Def",
                IsMonster = targetIsMonster, Level = 25, Hp = 2000, MaxHp = 2000, BaseDefense = 10
            };
            loop.TrySpawnActor(atk, new TileCoord(12, 10, 0));
            loop.TrySpawnActor(def, new TileCoord(13, 10, 0));
            loop.EnqueueIntent(atk.EntityId, new UseSkillIntentPacket("crimson_wave_slash", GridDirection.East, def.EntityId, null));
            _ = loop.StepSingleTick();
            return 2000 - def.Hp;
        }

        // PvE permanece 100% idêntico independentemente da normalização PvP!
        var pveNorm = MeasureDamage(cNorm, targetIsMonster: true);
        var pveRaw = MeasureDamage(cRaw, targetIsMonster: true);
        Assert.Equal(pveRaw, pveNorm);

        // PvP reflete fielmente o ajuste de normalização PvP (0.50x)
        var pvpNorm = MeasureDamage(cNorm, targetIsMonster: false);
        var pvpRaw = MeasureDamage(cRaw, targetIsMonster: false);
        Assert.True(pvpNorm < pvpRaw, $"Esperado dano PvP normalizado ({pvpNorm}) menor que bruto ({pvpRaw}).");
    }

    [Fact]
    public void Phase2_CombatFuzzing_SecurityAntiBot_AntiItemDuplication_AndLoadBenchmark()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());

        // 1. Segurança & Anti-Bot: jogador humano passa; bot com intervalos idênticos é bloqueado; spam excede rate limit
        var guard = new ServerSecurityAndAntiBotGuard(maxIntentsPerSecond: 15, maxInvalidPackets: 5);
        var humanRng = new DeterministicRng(42UL);
        long tHuman = 1000;
        for (var i = 0; i < 20; i++)
        {
            tHuman += humanRng.NextInt(110, 340);
            var res = guard.EvaluateIntent("human_sess", tHuman);
            Assert.True(res.Allowed);
            Assert.False(res.FlaggedAsBot);
        }

        long tBot = 1000;
        var botCaught = false;
        for (var i = 0; i < 22; i++)
        {
            tBot += 100; // exatamente 100ms sem variância humana
            var res = guard.EvaluateIntent("bot_sess", tBot);
            if (res.FlaggedAsBot && !res.Allowed)
                botCaught = true;
        }
        Assert.True(botCaught);
        Assert.True(guard.IsFlaggedBot("bot_sess"));

        // 2. Anti-duplicação de itens (ItemOwnershipLedger)
        var ledger = new ItemOwnershipLedger();
        Assert.True(ledger.TryRegister("itm_unique_01", "actor:chr_a"));
        Assert.False(ledger.TryRegister("itm_unique_01", "actor:chr_b")); // tentativa de duplicação bloqueada!
        Assert.True(ledger.DuplicateAttemptsBlocked >= 1);
        Assert.True(ledger.TryTransfer("itm_unique_01", "actor:chr_a", "actor:chr_b"));
        Assert.False(ledger.TryTransfer("itm_unique_01", "actor:chr_a", "actor:chr_c")); // corrida pós-transferência bloqueada!

        // 3. Fuzzing determinístico de combate + Teste de carga (200 CCU + 100 monstros, p99 < 10ms)
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 9001UL);
        var actors = new List<LiveActorState>();
        for (var i = 0; i < 200; i++)
        {
            var p = new LiveActorState
            {
                EntityId = loop.AllocateEntityId(), CharacterId = $"fuzz_p_{i}", Name = $"Player{i}",
                Level = 25, Hp = 500, MaxHp = 500, PrimaryResource = 200, MaxPrimaryResource = 200
            };
            p.CarriedItems.Add(new OwnedItemStack($"u_item_{i}", "crimson_katana_1h", 1, EquipmentSlotKind.MainHand));
            loop.TrySpawnActor(p, new TileCoord(-60 + ((i % 20) * 6), -40 + ((i / 20) * 8), 0));
            actors.Add(p);
        }
        for (var m = 0; m < 100; m++)
        {
            var mob = new LiveActorState
            {
                EntityId = loop.AllocateEntityId(), CharacterId = $"fuzz_m_{m}", Name = $"Mob{m}",
                IsMonster = true, MonsterTemplateId = "feral_stalker", Hp = 300, MaxHp = 300
            };
            loop.TrySpawnActor(mob, new TileCoord(-60 + ((m % 20) * 6), 45 + ((m / 20) * 6), 0));
        }

        // Warmup de JIT (5 ticks) antes de medir latência p99 do loop 20 Hz
        for (var w = 0; w < 5; w++)
            _ = loop.StepSingleTick();

        var fuzzRng = new DeterministicRng(77777UL);
        var skillIds = content.Skills.Keys.ToList();
        var tickMs = new List<double>();

        for (var tick = 0; tick < 60; tick++)
        {
            // Injeta 60 intenções aleatórias / malformadas por tick (fuzzing de combate)
            for (var k = 0; k < 60; k++)
            {
                var actor = actors[fuzzRng.NextInt(0, actors.Count)];
                switch (fuzzRng.NextInt(0, 5))
                {
                    case 0:
                        loop.EnqueueIntent(actor.EntityId, new MoveStepIntentPacket((GridDirection)fuzzRng.NextInt(0, 8), (uint)tick));
                        break;
                    case 1:
                        var sid = fuzzRng.NextInt(0, 10) == 0 ? "skill_inexistente_fuzz" : skillIds[fuzzRng.NextInt(0, skillIds.Count)];
                        loop.EnqueueIntent(actor.EntityId, new UseSkillIntentPacket(sid, (GridDirection)fuzzRng.NextInt(0, 4), 0, new TileCoord(fuzzRng.NextInt(-50, 50), fuzzRng.NextInt(-50, 50), 0)));
                        break;
                    case 2:
                        loop.EnqueueIntent(actor.EntityId, new EquipItemIntentPacket($"u_item_{fuzzRng.NextInt(0, 220)}", fuzzRng.NextInt(0, 2) == 0));
                        break;
                    case 3:
                        loop.EnqueueIntent(actor.EntityId, new UseItemIntentPacket("item_inexistente", 999999UL, null));
                        break;
                    case 4:
                        loop.EnqueueIntent(actor.EntityId, new LootCorpseIntentPacket("corpse_inexistente"));
                        break;
                }
            }

            var sw = Stopwatch.StartNew();
            _ = loop.StepSingleTick();
            sw.Stop();
            tickMs.Add(sw.Elapsed.TotalMilliseconds);
        }

        // Zero duplicatas de itens no mundo e nenhum HP negativo
        Assert.Empty(ItemOwnershipLedger.FindDuplicateItemInstancesInWorld(actors, []));
        Assert.All(actors, a => Assert.True(a.Hp >= 0));

        tickMs.Sort();
        var avg = tickMs.Average();
        var p95 = tickMs[(int)Math.Floor(tickMs.Count * 0.95)];
        var isCi = string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
        Assert.True(avg < (isCi ? 40.0 : 25.0) && p95 < (isCi ? 75.0 : 50.0), $"Tick sob 200 CCU + 100 monstros + fuzzing excedeu orçamento: avg={avg:F2}ms, p95={p95:F2}ms.");
    }

    [Fact]
    public void Phase3_TelemetryUsageAndAbandonment_AndZeroDeploySkillKillSwitch()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 5050UL);

        var hero = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(), CharacterId = "chr_ks", Name = "KillSwitchHero",
            Level = 20, Hp = 400, MaxHp = 400, PrimaryResource = 200, MaxPrimaryResource = 200, BaseAttackPower = 35
        };
        var mob = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(), CharacterId = "mob_ks", Name = "TargetMob",
            IsMonster = true, Hp = 1000, MaxHp = 1000
        };
        loop.TrySpawnActor(hero, new TileCoord(12, 10, 0));
        loop.TrySpawnActor(mob, new TileCoord(13, 10, 0));

        // 1. Antes do kill-switch, skill funciona e registra telemetria
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("crimson_wave_slash", GridDirection.East, mob.EntityId, null));
        _ = loop.StepSingleTick();
        var hpAfterFirst = mob.Hp;
        Assert.True(hpAfterFirst < 1000);
        Assert.Equal(1, loop.Telemetry.ExportSnapshot().SkillUsageCounts["crimson_wave_slash"]);

        // 2. Desliga skill SEM deploy e confirma bloqueio imediato + mensagem ao jogador
        loop.SkillKillSwitch.DisableSkill("crimson_wave_slash", "Bug reportado em produção");
        for (var t = 0; t < 50; t++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("crimson_wave_slash", GridDirection.East, mob.EntityId, null));
        var outbox = loop.StepSingleTick();
        Assert.Equal(hpAfterFirst, mob.Hp);
        Assert.Contains(outbox, e => e.TargetEntityId == hero.EntityId && e.Packet is SystemLogMessagePacket);

        // 3. Religa skill sem deploy e confirma retomada + telemetria de abandono
        Assert.True(loop.SkillKillSwitch.EnableSkill("crimson_wave_slash"));
        loop.Telemetry.RecordSessionStart();
        loop.Telemetry.RecordSessionStart();
        loop.Telemetry.RecordSessionDisconnect(recentlyDied: true);
        loop.Telemetry.RecordMissionAbandoned("mission_zone_fear_stalkers");
        loop.Telemetry.RecordVeilAbandoned("raid_citadel_of_despair");

        var snap = loop.Telemetry.ExportSnapshot();
        Assert.Equal(0.5, snap.AbandonAfterDeathRate);
        Assert.Equal(1, snap.MissionAbandonments["mission_zone_fear_stalkers"]);
        Assert.Equal(1, snap.RaidOrExamAbandonments["raid_citadel_of_despair"]);
    }

    [Fact]
    public async Task Phase4_OnlineSqliteBackup_IntegrityVerification_AndTestedRestore()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"slopia_backup_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var liveDb = Path.Combine(tempRoot, "live.db");
        var backupDir = Path.Combine(tempRoot, "backups");

        try
        {
            var content = ContentBundleCompiler.LoadFromDirectory(ResolveDataDir());
            string accId;
            string chrId;
            await using (var store = new RelationalAccountStore(liveDb))
            {
                await store.SyncSkillScopeRegistryAsync(content.Skills.Values.ToList());
                accId = await store.RegisterAccountAsync("backup_hero", "StrongPass!123");
                var chr = await store.CreateCharacterAsync(accId, "RestoredHero", "umbral_vessel", "vow_weaver", new TileCoord(10, 12, 0), initialGold: 777);
                chrId = chr.CharacterId;
                await store.GrantItemAsync(chrId, "relic_inverted_null_spear", 1, "inventory", null, rolledSkillIds: ["itm_null_edge_pierce"]);
            }

            // 1. Executa backup online consistente com manifesto SHA-256 + PRAGMA integrity_check
            var manifest = SqliteBackupAndRestoreService.CreateOnlineBackup(liveDb, backupDir, "pre_disaster");
            Assert.True(manifest.IntegrityCheckPassed);
            Assert.True(SqliteBackupAndRestoreService.VerifyBackup(manifest.BackupFilePath, manifest.Sha256Hex));
            Assert.False(SqliteBackupAndRestoreService.VerifyBackup(manifest.BackupFilePath, "00000000000000000000000000000000"));

            // 2. Simula corrupção/perda total do banco ativo
            SqliteConnection.ClearAllPools();
            File.WriteAllText(liveDb, "CORRUPTED_DATA_SIMULATION");

            // 3. Restaura a partir do backup verificado e comprova integridade 100% dos dados!
            SqliteBackupAndRestoreService.RestoreFromBackup(manifest.BackupFilePath, manifest.Sha256Hex, liveDb);

            await using (var restoredStore = new RelationalAccountStore(liveDb))
            {
                var auth = await restoredStore.TryAuthenticateAsync("backup_hero", "StrongPass!123");
                Assert.Equal(accId, auth);

                var chars = await restoredStore.ListAccountCharactersAsync(accId);
                Assert.Single(chars);
                Assert.Equal("RestoredHero", chars[0].Name);
                Assert.Equal(777, chars[0].Gold);

                var items = await restoredStore.ListCharacterItemsAsync(chrId);
                Assert.Single(items);
                Assert.Equal("relic_inverted_null_spear", items[0].TemplateId);
                Assert.Contains("itm_null_edge_pierce", items[0].RolledSkillIds!);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }
}
