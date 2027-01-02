using System.Text.Json;
using ApprovalStudio;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class ArchonOfOriginTests
{
    private static string RepoRoot
    {
        get
        {
            foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            {
                var dir = new DirectoryInfo(start);
                for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "Slopia.sln")))
                        return dir.FullName;
                }
            }
            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        }
    }
    private static string DataDir => Path.Combine(RepoRoot, "data");

    private static (AuthoritativeWorldLoop Loop, LiveActorState Archon, LiveActorState EnemyA, LiveActorState EnemyB, LiveActorState EnemyC) CreateArchonArena()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var (pak, _, _) = ApprovalPipeline.ApproveAndCompile(payload);
        var store = new HotReloadContentStore(ContentBundleCompiler.LoadFromBundleBytes(pak, revision: 1));
        var grid = new WorldGrid3D();
        for (var y = -18; y <= 18; y++)
        {
            for (var x = -18; x <= 18; x++)
                grid.SetTerrain(new TileCoord(x, y, 0), TerrainTileKind.Grass);
        }

        var loop = new AuthoritativeWorldLoop(store, grid)
        {
            EnforceTreeSkillUnlock = false,
            PvpFeatureFlagOverride = true
        };

        var archon = new LiveActorState
        {
            EntityId = 100,
            CharacterId = "archon_hero",
            Name = "Arconte",
            Level = 100,
            Hp = 5000,
            MaxHp = 5000,
            PrimaryResource = 500,
            MaxPrimaryResource = 500,
            BaseAttackPower = 150
        };
        var enemyA = new LiveActorState
        {
            EntityId = 200,
            CharacterId = "boss_alpha",
            Name = "Chefe Alfa",
            IsMonster = true,
            IsBoss = true,
            Level = 80,
            Hp = 250_000,
            MaxHp = 250_000,
            BaseAttackPower = 400
        };
        var enemyB = new LiveActorState
        {
            EntityId = 201,
            CharacterId = "mob_beta",
            Name = "Inimigo Beta",
            IsMonster = true,
            Level = 60,
            Hp = 60_000,
            MaxHp = 60_000,
            BaseAttackPower = 120
        };
        var enemyC = new LiveActorState
        {
            EntityId = 202,
            CharacterId = "mob_gamma",
            Name = "Inimigo Gamma",
            IsMonster = true,
            Level = 60,
            Hp = 60_000,
            MaxHp = 60_000,
            BaseAttackPower = 120
        };

        loop.TrySpawnActor(archon, new TileCoord(0, 0, 0), baseStepTicks: 4);
        loop.TrySpawnActor(enemyA, new TileCoord(3, 0, 0), baseStepTicks: 4);
        loop.TrySpawnActor(enemyB, new TileCoord(5, 0, 0), baseStepTicks: 4);
        loop.TrySpawnActor(enemyC, new TileCoord(6, 1, 0), baseStepTicks: 4);

        loop.InitializeCharacterVocationAndTree(
            archon,
            "guerreiro",
            ["ind_arconte_origem", "ind_infinito_espacial", "ind_santuario_cortes", "ind_punho_divergente", "ind_triade_punho", "ind_relampago_veloz"],
            treeSeed: 9999UL);

        return (loop, archon, enemyA, enemyB, enemyC);
    }

    private static List<OutboundEnvelope> Cast(AuthoritativeWorldLoop loop, LiveActorState caster, string skillId, ulong targetId = 0, TileCoord? tile = null)
    {
        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket(skillId, GridDirection.East, targetId, tile));
        return loop.StepSingleTick().ToList();
    }

    [Fact]
    public void Catalog_TreeVariant_AndAssets_AreComplete_Pure20SkillsOnly_ZeroUpgrades_ZeroIpLeaks()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var report = ApprovalPipeline.AuditPayload(payload);
        Assert.True(report.IsApproved, $"Approval failed: Schema={report.SchemaErrors.Count}, IP={report.IpLeaks.Count}");
        Assert.Empty(report.IpLeaks);

        // 20 skills do Arconte: todas 0 custo, 0 CD, 0 castTime, IsUnrestrictedZeroCooldown = true
        var archonSkills = payload.Skills.Where(s => s.Id.StartsWith("arconte_", StringComparison.Ordinal)).ToList();
        Assert.Equal(20, archonSkills.Count);
        Assert.All(archonSkills, s =>
        {
            Assert.Equal(0, s.CooldownMs);
            Assert.Equal(0, s.CastTimeMs);
            Assert.Equal(0, s.ResourceCost);
            Assert.True(s.IsUnrestrictedZeroCooldown);
        });

        // Árvore pura de 20 nós sem melhorias e sem pontes
        var variant = payload.TreeVariants!.Single(v => v.VariantId == "var_arconte_origem_v1");
        Assert.True(variant.IsPureSkillsOnlyTree);
        Assert.Equal(20, variant.Nodes.Count);
        Assert.Empty(variant.Bridges);
        Assert.All(variant.Nodes, n => Assert.False(string.IsNullOrWhiteSpace(n.GrantedSkillId)));

        // 25 criaturas colossais + 25 sprites únicas + 25 strips 4F presentes no disco
        Assert.Equal(25, payload.ArchonCreationCreatures!.Count);
        foreach (var c in payload.ArchonCreationCreatures)
        {
            Assert.True(File.Exists(Path.Combine(DataDir, "sprites", "summons", $"outfit_{c.OutfitId}.png")));
            Assert.True(File.Exists(Path.Combine(DataDir, "sprites", "summons", $"outfit_{c.OutfitId}_walk.png")));
        }

        // 22 folhas VFX do Arconte registradas e presentes
        var manifest = JsonSerializer.Deserialize<VfxManifestDocument>(
            File.ReadAllText(Path.Combine(DataDir, "sprites", "vfx", "vfx_manifest.json")),
            ContentBundleCompiler.JsonOptions)!;
        var archonVfx = manifest.Assets.Where(a => a.AssetId.StartsWith("vfx_archon_", StringComparison.Ordinal)).ToList();
        Assert.Equal(22, archonVfx.Count);
        foreach (var v in archonVfx)
            Assert.True(File.Exists(Path.Combine(RepoRoot, v.RelativePath.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Fact]
    public void Skill1_InfiniteSource_And_Skill2_SubmissionDecree_ForceBossToKneelAndMaxStats()
    {
        var (loop, archon, boss, _, _) = CreateArchonArena();

        // Skill 1: Fonte Inesgotável
        Cast(loop, archon, "arconte_fonte_inesgotavel");
        Assert.True(archon.ArchonInfiniteStatsActive);
        Assert.Equal(9_999_999, archon.MaxHp);
        Assert.Equal(9_999_999, archon.BaseAttackPower);

        // Skill 2: Decreto de Submissão (força inclusive Boss a se ajoelhar; desligar solta imediatamente!)
        Cast(loop, archon, "arconte_decreto_submissao");
        Assert.True(archon.ArchonSubmissionAuraActive);
        Assert.True(loop.IsActorKneelingBySubmission(boss));

        Cast(loop, archon, "arconte_decreto_submissao");
        Assert.False(archon.ArchonSubmissionAuraActive);
        Assert.False(loop.IsActorKneelingBySubmission(boss));
    }

    [Fact]
    public void Skill3_SixPathsHeritage_Gudodama_Amenotejikara_And_ChibakuTensei_KillBoss()
    {
        var (loop, archon, boss, enemyB, _) = CreateArchonArena();
        Cast(loop, archon, "arconte_heranca_seis_caminhos");
        Assert.True(archon.ArchonSixPathsActive);

        // Amenotejikara: troca instantânea entre Arconte e Inimigo B
        var archonPosBefore = loop.Grid.GetEntity(archon.EntityId)!.Position;
        var enemyBPosBefore = loop.Grid.GetEntity(enemyB.EntityId)!.Position;
        loop.EnqueueIntent(archon.EntityId, new ArchonSubSkillIntentPacket(ArchonSubActionKind.SixPathsAmenotejikaraSwap, enemyB.EntityId));
        loop.StepSingleTick();
        Assert.Equal(enemyBPosBefore, loop.Grid.GetEntity(archon.EntityId)!.Position);
        Assert.Equal(archonPosBefore, loop.Grid.GetEntity(enemyB.EntityId)!.Position);

        // Chibaku Tensei dos Seis Caminhos: derrota instantaneamente inclusive chefes!
        loop.EnqueueIntent(archon.EntityId, new ArchonSubSkillIntentPacket(ArchonSubActionKind.SixPathsChibakuTensei, boss.EntityId));
        loop.StepSingleTick();
        Assert.True(boss.Hp <= 0);
    }

    [Fact]
    public void Skill4_GatesOfCreation_Stacks5DistinctCreaturesPerCast_And_Skill8_Creates5DistinctClassClones()
    {
        var (loop, archon, _, _, _) = CreateArchonArena();

        // Skill 4: 2 usos consecutivos sem CD = 10 criaturas colossais (5 distintas por cast!)
        Cast(loop, archon, "arconte_portoes_criacao");
        var firstWave = loop.GetActorsSnapshot().Where(a => a.IsArchonCreationCreature && a.OwnerEntityId == archon.EntityId).ToList();
        Assert.Equal(5, firstWave.Count);
        Assert.Equal(5, firstWave.Select(c => c.ArchonCreatureAbility).Distinct().Count());

        Cast(loop, archon, "arconte_portoes_criacao");
        var twoWaves = loop.GetActorsSnapshot().Where(a => a.IsArchonCreationCreature && a.OwnerEntityId == archon.EntityId).ToList();
        Assert.Equal(10, twoWaves.Count);

        // Skill 8: Legião dos Reflexos — 5 clones com 5 individualidades diferentes (excluindo Arconte)
        Cast(loop, archon, "arconte_legiao_reflexos");
        var clones = loop.GetActorsSnapshot().Where(a => a.IsArchonReflectionClone && a.OwnerEntityId == archon.EntityId).ToList();
        Assert.Equal(5, clones.Count);
        Assert.Equal(5, clones.Select(c => c.ArchonCloneIndividualityId).Distinct().Count());
        Assert.DoesNotContain(clones, c => c.ArchonCloneIndividualityId == "ind_arconte_origem");
    }

    [Fact]
    public void Skill5_PrimordialMycelium_InfectsCreatesNestsAndCancelsAllOnSecondCast()
    {
        var (loop, archon, _, enemyB, _) = CreateArchonArena();

        Cast(loop, archon, "arconte_micelio_primordial", enemyB.EntityId);
        Assert.True(enemyB.IsMyceliumInfected);
        Assert.True(loop.ActiveArchonMyceliumNests.Count >= 1);

        // Segundo uso enquanto existe criatura/ninho contaminado CANCELA TUDO!
        Cast(loop, archon, "arconte_micelio_primordial", enemyB.EntityId);
        Assert.Empty(loop.ActiveArchonMyceliumNests);
        Assert.DoesNotContain(loop.GetActorsSnapshot(), a => a.MyceliumOwnerEntityId == archon.EntityId);
    }

    [Fact]
    public void Skill6_DomainPantheon_Skill7_HeavensJudgment_Skill10_DragonDive_Skill11_Roulette_Skill17_Blessing()
    {
        var (loop, archon, boss, _, _) = CreateArchonArena();
        var bossHp0 = boss.Hp;

        Cast(loop, archon, "arconte_dominio_panteao");
        Assert.Contains(loop.ActiveAnimeDomains, d => d.SkillId == "arconte_dominio_panteao" && !d.IsOpenBarrier);

        Cast(loop, archon, "arconte_juizo_ceus");
        Cast(loop, archon, "arconte_juizo_ceus"); // empilhável!
        Assert.Equal(2, loop.ActiveArchonHeavensJudgments.Count);

        Cast(loop, archon, "arconte_chuva_dragoes");
        Assert.True(archon.ArchonDragonDiveActive);

        Cast(loop, archon, "arconte_roleta_destino", boss.EntityId);
        Assert.False(string.IsNullOrWhiteSpace(archon.ArchonRouletteSkillName));

        Cast(loop, archon, "arconte_bencao_panteoes");
        Assert.True(archon.ArchonPantheonBlessingUntilTick > loop.CurrentTick + 5900);

        for (var t = 0; t < 30; t++)
            loop.StepSingleTick();

        Assert.True(boss.Hp < bossHp0);
    }

    [Fact]
    public void Skill9_InviolableExistence_IsAbsolutelyImmortal_And_Retaliates7x()
    {
        var (loop, archon, boss, _, _) = CreateArchonArena();
        var hpBefore = archon.Hp;
        Cast(loop, archon, "arconte_existencia_inviolavel");
        Assert.True(archon.ArchonInviolableActive);

        // Coloca o boss adjacente e faz o boss bater no Arconte
        loop.Grid.TryTeleportEntity(boss.EntityId, new TileCoord(1, 0, 0));
        boss.LockedTargetEntityId = archon.EntityId;
        var bossHpBefore = boss.Hp;
        for (var t = 0; t < 25; t++)
            loop.StepSingleTick();

        // Arconte não perde 1 único ponto de vida e o boss sofre Retaliação x7!
        Assert.Equal(hpBefore, archon.Hp);
        Assert.True(boss.Hp < bossHpBefore, "Boss deveria ter sofrido Retaliacao x7 ao golpear Existencia Inviolavel!");
    }

    [Fact]
    public void Skill12_VeilOfNonexistence_IsTrueServerSideInvisible_EvenWithTrueSightAndAttacking()
    {
        var (loop, archon, _, _, _) = CreateArchonArena();
        var observer = new LiveActorState
        {
            EntityId = 101,
            CharacterId = "observer_player",
            Name = "Observador",
            Level = 80,
            Hp = 3000,
            MaxHp = 3000,
            DetectionSenseUntilTick = 99999, // visão verdadeira ativa!
            DetectionRadiusSqm = 20
        };
        loop.TrySpawnActor(observer, new TileCoord(1, 1, 0), baseStepTicks: 4);

        Assert.True(loop.CanObserverPerceiveActor(observer, archon));
        Cast(loop, archon, "arconte_veu_inexistente");
        Assert.True(archon.ArchonTrueInvisibilityActive);
        Assert.False(loop.CanObserverPerceiveActor(observer, archon));

        // Usar skill ofensiva NÃO quebra o Véu do Inexistente!
        Cast(loop, archon, "arconte_juizo_ceus");
        Assert.True(archon.ArchonTrueInvisibilityActive);
        Assert.False(loop.CanObserverPerceiveActor(observer, archon));
    }

    [Fact]
    public void Skill13_SovereignWill_ControlsAllEnemiesOnScreenIntoFightingEachOther()
    {
        var (loop, archon, boss, enemyB, _) = CreateArchonArena();

        Cast(loop, archon, "arconte_vontade_soberana");
        Assert.True(boss.IsUnderSovereignWill);
        Assert.True(enemyB.IsUnderSovereignWill);
        Assert.NotEqual(archon.EntityId, boss.SovereignWillAssignedTargetId);
    }

    [Fact]
    public void Skill14_AbsoluteSentence_PropagatesTo2NearestEnemiesOnDeath_AndCancelsAllOnRecast()
    {
        var (loop, archon, boss, enemyB, enemyC) = CreateArchonArena();
        enemyB.Hp = 50;

        Cast(loop, archon, "arconte_sentenca_absoluta", enemyB.EntityId);
        Assert.True(enemyB.HasAbsoluteSentence(loop.CurrentTick));

        // Ao morrer enemyB, a Sentença se propaga na hora para os 2 inimigos mais próximos (boss e enemyC)!
        for (var t = 0; t < 15; t++)
            loop.StepSingleTick();
        Assert.True(enemyB.Hp <= 0);
        Assert.True(boss.HasAbsoluteSentence(loop.CurrentTick));
        Assert.True(enemyC.HasAbsoluteSentence(loop.CurrentTick));

        // Usar de novo cancela toda a cadeia instantaneamente!
        Cast(loop, archon, "arconte_sentenca_absoluta");
        Assert.False(boss.HasAbsoluteSentence(loop.CurrentTick));
        Assert.False(enemyC.HasAbsoluteSentence(loop.CurrentTick));
    }

    [Fact]
    public void Skill15_EventHorizon_PullsAndInstantlyKillsBossOnContact()
    {
        var (loop, archon, boss, _, _) = CreateArchonArena();

        Cast(loop, archon, "arconte_horizonte_eventos", boss.EntityId, new TileCoord(3, 0, 0));
        Assert.Single(loop.ActiveArchonBlackHoles);
        loop.StepSingleTick();
        Assert.True(boss.Hp <= 0);
    }

    [Fact]
    public void Skill16_EternalFlame_PersistsAfterToggleOff_AndGrowsExponentially()
    {
        var (loop, archon, boss, _, _) = CreateArchonArena();
        Cast(loop, archon, "arconte_chama_eterna");
        Assert.True(boss.HasEternalFlame);
        var dps0 = boss.EternalFlameCurrentDps;

        // Desliga a aura — o fogo no alvo NÃO se apaga e continua crescendo +15%/s!
        Cast(loop, archon, "arconte_chama_eterna");
        Assert.False(archon.ArchonEternalFlameAuraActive);
        for (var t = 0; t < 45; t++)
            loop.StepSingleTick();

        Assert.True(boss.HasEternalFlame);
        Assert.True(boss.EternalFlameCurrentDps > dps0 * 1.25);
    }

    [Fact]
    public void Skill18_TimeZero_Skill19_Reversal_And_Skill20_BigBang_WorkFaithfully()
    {
        var (loop, archon, boss, enemyB, enemyC) = CreateArchonArena();

        // Grava histórico para Skill 19 (Reversão)
        for (var t = 0; t < 10; t++)
            loop.StepSingleTick();
        var oldBossPos = loop.Grid.GetEntity(boss.EntityId)!.Position;
        boss.Hp = 100_000;
        loop.StepSingleTick();
        // Boss "se cura" e foge para longe
        boss.Hp = 240_000;
        loop.Grid.TryTeleportEntity(boss.EntityId, new TileCoord(12, 0, 0));

        // Skill 19: Reversão desfaz a cura e a fuga do boss (volta para a posição gravada 10s atrás)!
        Cast(loop, archon, "arconte_reversao");
        var rewoundPos = loop.Grid.GetEntity(boss.EntityId)!.Position;
        Assert.True(rewoundPos.ChebyshevDistance2D(oldBossPos) <= 2, $"Boss deveria ter voltado da fuga (X=12) para perto de {oldBossPos}, mas ficou em {rewoundPos}");

        // Skill 18: Tempo Zero congela o mundo e acumula dano que explode no final!
        Cast(loop, archon, "arconte_tempo_zero");
        Assert.True(loop.IsWorldArchonTimeStopActive);
        Assert.True(loop.IsActorFrozenByTimeStop(boss));
        Assert.False(loop.IsActorFrozenByTimeStop(archon));

        // Skill 20: Big Bang (encerra Tempo Zero primeiro para testar morte instantânea imediata do mapa inteiro)
        for (var t = 0; t < 305; t++)
            loop.StepSingleTick();
        Assert.False(loop.IsWorldArchonTimeStopActive);

        Cast(loop, archon, "arconte_juizo_final_big_bang");
        Assert.True(boss.Hp <= 0);
        Assert.True(enemyB.Hp <= 0);
        Assert.True(enemyC.Hp <= 0);
        Assert.True(archon.Hp > 0);
    }

    [Fact]
    public void WireCodec_RoundTrips_ArchonSubSkillIntent_And_ArchonWorldStateSync()
    {
        var sub = new ArchonSubSkillIntentPacket(ArchonSubActionKind.SixPathsChibakuTensei, 200, 201, new TileCoord(4, 5, 0), 1);
        var subDec = (ArchonSubSkillIntentPacket)PacketCodec.DecodeFrame(PacketCodec.Encode(sub));
        Assert.Equal(sub.SubAction, subDec.SubAction);
        Assert.Equal(sub.TargetEntityId, subDec.TargetEntityId);
        Assert.Equal(sub.TargetTile, subDec.TargetTile);

        var sync = new ArchonWorldStateSyncPacket(
            true, true, true, true, true, true, true, true,
            290_000, 14_000, 100, true, 200, "Vazio Roxo", "Gojo", 300, 1800, 400,
            [new ArchonBlackHoleWireEntry(1, new TileCoord(2, 3, 0), 14, 55_000)],
            [new ArchonMyceliumNestWireEntry(new TileCoord(1, 2, 0), 2)],
            [new ArchonEntityMarkWireEntry(200, (ushort)ArchonEntityMarkFlags.Kneeling, 201, 4, 58, 12345, "Dragao Solar", "#FACC15")],
            [new ArchonCalamityPulseWireEntry(10, new TileCoord(0, 0, 0), new TileCoord(3, 0, 0), 0.5f, "#FACC15")]);
        var syncDec = (ArchonWorldStateSyncPacket)PacketCodec.DecodeFrame(PacketCodec.Encode(sync));
        Assert.True(syncDec.SelfHasInfiniteStats);
        Assert.True(syncDec.SelfIsTrueInvisible);
        Assert.Single(syncDec.BlackHoles);
        Assert.Single(syncDec.MyceliumNests);
        Assert.Single(syncDec.MarkedEntities);
        Assert.Single(syncDec.ActivePulses);
    }

    [Fact]
    public void IndividualityGradeClassification_AndWeightedRarityRoll_RespectsJjkHierarchyAndExact01PercentArchon()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var (pak, _, _) = ApprovalPipeline.ApproveAndCompile(payload);
        var content = ContentBundleCompiler.LoadFromBundleBytes(pak, revision: 1);

        // 1. Verifica classificações de Grau de todas as 14 individualidades
        Assert.Equal(PowerGrade.Anomaly, content.Individualities["ind_arconte_origem"].Grade);
        Assert.Equal(0.0001, SixPathTreeEngine.ResolveFixedRollChance(content.Individualities["ind_arconte_origem"], content));
        Assert.Equal(PowerGrade.SpecialGrade, content.Individualities["ind_infinito_espacial"].Grade);
        Assert.Equal(PowerGrade.SpecialGrade, content.Individualities["ind_santuario_cortes"].Grade);
        Assert.Equal(PowerGrade.SpecialGrade, content.Individualities["ind_rainha_espelho"].Grade);
        Assert.Equal(PowerGrade.SpecialGrade, content.Individualities["ind_acervo_espirito"].Grade);
        Assert.Equal(PowerGrade.SpecialGrade, content.Individualities["ind_porao_lagrimas"].Grade);
        Assert.Equal(PowerGrade.SemiSpecial, content.Individualities["ind_dez_sombras"].Grade);
        Assert.Equal(PowerGrade.SemiSpecial, content.Individualities["ind_cem_palmas"].Grade);
        Assert.Equal(PowerGrade.SemiSpecial, content.Individualities["ind_verbo_abissal"].Grade);
        Assert.Equal(PowerGrade.Grade1, content.Individualities["ind_correntes_escarlate"].Grade);
        Assert.Equal(PowerGrade.Grade1, content.Individualities["ind_elastico_adesivo"].Grade);
        Assert.Equal(PowerGrade.Grade1, content.Individualities["ind_relampago_veloz"].Grade);
        Assert.Equal(PowerGrade.Grade2, content.Individualities["ind_punho_divergente"].Grade);
        Assert.Equal(PowerGrade.Grade2, content.Individualities["ind_triade_punho"].Grade);

        // 2. Simula 100.000 criações de personagem (6 caminhos cada) e valida distribuição real de raridade!
        const int totalChars = 100_000;
        var rng = new DeterministicRng(0xA1C047E2027UL);
        var hitsById = content.Individualities.Keys.ToDictionary(k => k, _ => 0, StringComparer.Ordinal);

        for (var i = 0; i < totalChars; i++)
        {
            var rolled = SixPathTreeEngine.RollIndividualitiesForCharacter(content, 6, rng);
            Assert.Equal(6, rolled.Count);
            Assert.Equal(6, rolled.Distinct(StringComparer.Ordinal).Count());
            foreach (var id in rolled)
                hitsById[id]++;
        }

        // Arconte da Origem (Acima do Grau Especial): exatamente ~0,01% (esperado ~10 em 100.000; faixa estatística 2..25)
        var archonRate = hitsById["ind_arconte_origem"] / (double)totalChars;
        Assert.InRange(archonRate, 0.00002, 0.00025);

        // Média de aparição por Grau: Grade2 > Grade1 > SemiSpecial > SpecialGrade >> Anomaly (0,1%)
        double AvgRate(PowerGrade g) => content.Individualities.Values
            .Where(i => i.Grade == g)
            .Average(i => hitsById[i.Id] / (double)totalChars);

        var rG2 = AvgRate(PowerGrade.Grade2);
        var rG1 = AvgRate(PowerGrade.Grade1);
        var rSemi = AvgRate(PowerGrade.SemiSpecial);
        var rSpec = AvgRate(PowerGrade.SpecialGrade);
        var rAnom = AvgRate(PowerGrade.Anomaly);

        Assert.True(rG2 > rG1, $"Esperado Grade2 ({rG2:P2}) > Grade1 ({rG1:P2})");
        Assert.True(rG1 > rSemi, $"Esperado Grade1 ({rG1:P2}) > SemiSpecial ({rSemi:P2})");
        Assert.True(rSemi > rSpec, $"Esperado SemiSpecial ({rSemi:P2}) > SpecialGrade ({rSpec:P2})");
        Assert.True(rSpec > rAnom * 20.0, $"Esperado SpecialGrade ({rSpec:P2}) >> Anomaly ({rAnom:P3})");
    }

    [Fact]
    public void PlaytestFixes_MyceliumGrantsXp_OwnSummonsNeverBodyBlockOwner_AndDomainSummonsDespawnWithDomain()
    {
        var (loop, archon, _, enemyB, enemyC) = CreateArchonArena();

        // 1. Micélio Primordial: criatura contaminada mata inimigo -> Arconte ganha XP!
        var xpBefore = archon.Xp;
        var levelBefore = archon.Level;
        enemyC.Hp = 100;
        loop.Grid.TryTeleportEntity(enemyB.EntityId, new TileCoord(4, 0, 0));
        loop.Grid.TryTeleportEntity(enemyC.EntityId, new TileCoord(5, 0, 0));

        Cast(loop, archon, "arconte_micelio_primordial", enemyB.EntityId);
        Assert.True(enemyB.IsMyceliumInfected);
        // Criatura contaminada também não bloqueia passagem do dono!
        Assert.Equal(archon.EntityId, loop.Grid.GetEntity(enemyB.EntityId)!.OwnerEntityId);

        // Cancelar o Micélio desfaz o monstro original contaminado e também concede XP ao Arconte!
        Cast(loop, archon, "arconte_micelio_primordial", enemyB.EntityId);
        Assert.True(archon.Xp > xpBefore || archon.Level > levelBefore, "Cancelar Micelio em monstro contaminado deve conceder XP ao Arconte!");

        // 2. Invocações da Skill 4 (Portões da Criação) não bloqueiam o Arconte de caminhar por cima delas!
        Cast(loop, archon, "arconte_portoes_criacao");
        var creature = loop.GetActorsSnapshot().First(a => a.IsArchonCreationCreature && a.OwnerEntityId == archon.EntityId);
        var creatureBody = loop.Grid.GetEntity(creature.EntityId)!;
        Assert.Equal(archon.EntityId, creatureBody.OwnerEntityId);
        // Coloca a criatura exatamente à direita do Arconte e faz o Arconte andar para cima do tile dela!
        var archonPos = loop.Grid.GetEntity(archon.EntityId)!.Position;
        var adjTile = new TileCoord(archonPos.X + 1, archonPos.Y, archonPos.Z);
        Assert.True(loop.Grid.TryTeleportEntity(creature.EntityId, adjTile));
        loop.EnqueueIntent(archon.EntityId, new MoveStepIntentPacket(GridDirection.East, 1));
        loop.StepSingleTick();
        Assert.Equal(adjTile, loop.Grid.GetEntity(archon.EntityId)!.Position);

        // 3. Invocações criadas pelo Domínio (Skill 6 — Panteão Absoluto) somem EXATAMENTE quando o Domínio acaba!
        Cast(loop, archon, "arconte_dominio_panteao");
        for (var t = 0; t < 115; t++) // > 5s para disparar ao menos 1 invocação do Domínio
            loop.StepSingleTick();
        var domainSummonsDuring = loop.GetActorsSnapshot()
            .Where(a => a.IsSummon && a.BoundDomainOwnerEntityId == archon.EntityId && a.BoundDomainSkillId == "arconte_dominio_panteao")
            .ToList();
        Assert.NotEmpty(domainSummonsDuring);
        Assert.All(domainSummonsDuring, s => Assert.Equal(archon.EntityId, loop.Grid.GetEntity(s.EntityId)!.OwnerEntityId));

        // Avança até o fim exato do Domínio (60s = 1200 ticks) -> todas as invocações do Domínio devem sumir juntas!
        for (var t = 0; t < 1120; t++)
            loop.StepSingleTick();
        Assert.DoesNotContain(loop.ActiveAnimeDomains, d => d.OwnerEntityId == archon.EntityId && d.SkillId == "arconte_dominio_panteao");
        var domainSummonsAfter = loop.GetActorsSnapshot()
            .Where(a => a.IsSummon && a.BoundDomainOwnerEntityId == archon.EntityId && a.BoundDomainSkillId == "arconte_dominio_panteao")
            .ToList();
        Assert.Empty(domainSummonsAfter);
    }
}
