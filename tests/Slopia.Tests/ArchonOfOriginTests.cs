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

    [Fact]
    public void Skill5_PrimordialMycelium_InfectedCreaturesDescendAndAscendStairsAcrossFloorsToHuntAndInfect()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var (pak, _, _) = ApprovalPipeline.ApproveAndCompile(payload);
        var store = new HotReloadContentStore(ContentBundleCompiler.LoadFromBundleBytes(pak, revision: 1));
        var grid = new WorldGrid3D();

        // Constrói 3 andares: Z=-1 (subterrâneo), Z=0 (térreo), Z=+1 (torre)
        for (var y = -12; y <= 12; y++)
        {
            for (var x = -12; x <= 12; x++)
            {
                grid.SetTerrain(new TileCoord(x, y, 0), TerrainTileKind.Grass);
                grid.SetTerrain(new TileCoord(x, y, -1), TerrainTileKind.DungeonFloor);
                grid.SetTerrain(new TileCoord(x, y, 1), TerrainTileKind.WoodFloor);
            }
        }
        // Escada Z=0 -> Z=-1 e volta Z=-1 -> Z=0 em (6, 0)
        grid.SetTerrain(new TileCoord(6, 0, 0), TerrainTileKind.StairsDown);
        grid.SetTerrain(new TileCoord(6, 0, -1), TerrainTileKind.StairsUp);
        // Escada Z=0 -> Z=+1 em (-5, 0)
        grid.SetTerrain(new TileCoord(-5, 0, 0), TerrainTileKind.StairsUp);
        grid.SetTerrain(new TileCoord(-5, 0, 1), TerrainTileKind.StairsDown);

        var loop = new AuthoritativeWorldLoop(store, grid) { EnforceTreeSkillUnlock = false };
        var archon = new LiveActorState
        {
            EntityId = 100, CharacterId = "archon_stairs", Name = "Arconte", Level = 100,
            Hp = 5000, MaxHp = 5000, PrimaryResource = 500, MaxPrimaryResource = 500, BaseAttackPower = 150
        };
        var hostZero = new LiveActorState
        {
            EntityId = 200, CharacterId = "host_z0", Name = "Hospedeiro Z0", IsMonster = true, Level = 50,
            Hp = 80_000, MaxHp = 80_000, BaseAttackPower = 3_000, HomeSpawn = new TileCoord(2, 0, 0)
        };
        var undergroundEnemy = new LiveActorState
        {
            EntityId = 201, CharacterId = "mob_z_minus1", Name = "Criatura Subterranea", IsMonster = true, Level = 50,
            Hp = 6_000, MaxHp = 6_000, BaseAttackPower = 100, HomeSpawn = new TileCoord(7, 4, -1)
        };
        var towerEnemy = new LiveActorState
        {
            EntityId = 202, CharacterId = "mob_z_plus1", Name = "Guardiao da Torre", IsMonster = true, Level = 50,
            Hp = 6_000, MaxHp = 6_000, BaseAttackPower = 100, HomeSpawn = new TileCoord(-6, 4, 1)
        };

        loop.TrySpawnActor(archon, new TileCoord(0, 0, 0), baseStepTicks: 4);
        loop.TrySpawnActor(hostZero, new TileCoord(2, 0, 0), baseStepTicks: 4);
        loop.TrySpawnActor(undergroundEnemy, new TileCoord(7, 4, -1), baseStepTicks: 4);
        loop.TrySpawnActor(towerEnemy, new TileCoord(-6, 4, 1), baseStepTicks: 4);
        loop.InitializeCharacterVocationAndTree(archon, "guerreiro", ["ind_arconte_origem"], treeSeed: 1234UL);

        // Contamina o único monstro do andar Z=0 -> deve ir até a escada, DESCER para Z=-1, MATAR undergroundEnemy e convertê-lo!
        Cast(loop, archon, "arconte_micelio_primordial", hostZero.EntityId);
        Assert.True(hostZero.IsMyceliumInfected);

        var descendedToSub = false;
        var convertedSub = false;
        for (var t = 0; t < 200; t++)
        {
            loop.StepSingleTick();
            if (loop.Grid.GetEntity(hostZero.EntityId)?.Position.Z == -1)
                descendedToSub = true;
            if (undergroundEnemy.Hp <= 0 && loop.GetActorsSnapshot().Any(a => a.IsMyceliumInfected && a.EntityId != hostZero.EntityId && loop.Grid.GetEntity(a.EntityId)?.Position.Z == -1))
            {
                convertedSub = true;
                break;
            }
        }
        Assert.True(descendedToSub, "Criatura infectada deveria ter descido a escada para Z=-1!");
        Assert.True(convertedSub, "Criatura infectada em Z=-1 deveria matar o inimigo subterraneo e so entao converte-lo em infectado!");

        // Agora que Z=-1 está 100% contaminado e só resta towerEnemy em Z=+1, os infectados devem SUBIR Z=-1 -> Z=0 -> Z=+1, MATAR e converter towerEnemy!
        var convertedTower = false;
        for (var t = 0; t < 450; t++)
        {
            loop.StepSingleTick();
            if (towerEnemy.Hp <= 0 && loop.GetActorsSnapshot().Any(a => a.IsMyceliumInfected && loop.Grid.GetEntity(a.EntityId)?.Position.Z == 1))
            {
                convertedTower = true;
                break;
            }
        }
        Assert.True(convertedTower, "Criaturas infectadas deveriam subir as escadas de Z=-1 -> Z=0 -> Z=+1, matar e converter o Guardiao da Torre!");
    }

    [Fact]
    public void Skill9_InviolableExistence_Retaliates7xOnEnemySummonAndOwner_BlocksOhko_AndReturnsFromLava()
    {
        var (loop, archon, _, _, _) = CreateArchonArena();
        var rival = new LiveActorState
        {
            EntityId = 150, CharacterId = "rival_archon", Name = "Rival", Level = 100,
            Hp = 500_000, MaxHp = 500_000, PrimaryResource = 5000, MaxPrimaryResource = 5000, BaseAttackPower = 1_000
        };
        var rivalSummon = new LiveActorState
        {
            EntityId = 151, CharacterId = "rival_sum", Name = "Invocacao Rival", IsSummon = true, OwnerEntityId = rival.EntityId,
            Level = 100, Hp = 500_000, MaxHp = 500_000, BaseAttackPower = 2_000, SummonExpiresAtTick = 99_999
        };
        loop.TrySpawnActor(rival, new TileCoord(0, 4, 0), baseStepTicks: 4);
        loop.TrySpawnActor(rivalSummon, new TileCoord(1, 0, 0), baseStepTicks: 4);
        loop.InitializeCharacterVocationAndTree(rival, "guerreiro", ["ind_arconte_origem"], treeSeed: 4321UL);

        Cast(loop, archon, "arconte_existencia_inviolavel");
        var archonHp0 = archon.Hp;
        var rivalHp0 = rival.Hp;
        var summonHp0 = rivalSummon.Hp;

        // Invocação inimiga ataca o Arconte com Existência Inviolável -> Arconte 0 dano, TANTO a invocação QUANTO o dono sofrem Retaliação x7!
        rivalSummon.LockedTargetEntityId = archon.EntityId;
        for (var t = 0; t < 25; t++)
            loop.StepSingleTick();

        Assert.Equal(archonHp0, archon.Hp);
        Assert.True(rivalSummon.Hp < summonHp0, "Invocacao atacante deveria sofrer Retaliacao x7!");
        Assert.True(rival.Hp < rivalHp0, "Dono da invocacao atacante TAMBEM deveria sofrer Retaliacao x7!");

        // Rival tenta OHKOs máximos (Chibaku Tensei, Horizonte de Eventos, Sentença Absoluta, Big Bang) contra Skill 9 -> NADA passa!
        Cast(loop, rival, "arconte_heranca_seis_caminhos");
        loop.EnqueueIntent(rival.EntityId, new ArchonSubSkillIntentPacket(ArchonSubActionKind.SixPathsChibakuTensei, archon.EntityId));
        loop.StepSingleTick();
        Cast(loop, rival, "arconte_horizonte_eventos", archon.EntityId, new TileCoord(0, 0, 0));
        Cast(loop, rival, "arconte_sentenca_absoluta", archon.EntityId);
        Cast(loop, rival, "arconte_juizo_final_big_bang");
        for (var t = 0; t < 5; t++)
            loop.StepSingleTick();

        Assert.Equal(archonHp0, archon.Hp);
        Assert.False(archon.HasAbsoluteSentence(loop.CurrentTick));

        // Pisar/cair em zona letal (Lava) com Skill 9 devolve o Arconte ao último ponto seguro sem perder HP!
        var safePos = loop.Grid.GetEntity(archon.EntityId)!.Position;
        var hazardTile = new TileCoord(-10, -10, 0);
        Assert.True(loop.Grid.TryTeleportEntity(archon.EntityId, hazardTile));
        loop.Grid.SetTerrain(hazardTile, TerrainTileKind.Lava);
        loop.StepSingleTick();
        Assert.Equal(safePos, loop.Grid.GetEntity(archon.EntityId)!.Position);
        Assert.Equal(archonHp0, archon.Hp);
    }

    [Fact]
    public void Skill14_AbsoluteSentence_CannotBeCleansed_ByPurificationSkills()
    {
        var (loop, archon, _, _, _) = CreateArchonArena();
        var rival = new LiveActorState
        {
            EntityId = 160, CharacterId = "rival_healer", Name = "Curandeiro Rival", Level = 100,
            Hp = 200_000, MaxHp = 200_000, PrimaryResource = 5000, MaxPrimaryResource = 5000, BaseAttackPower = 200
        };
        loop.TrySpawnActor(rival, new TileCoord(2, 0, 0), baseStepTicks: 4);
        loop.InitializeCharacterVocationAndTree(rival, "mago", ["ind_correntes_escarlate"], treeSeed: 555UL);

        Cast(loop, archon, "arconte_sentenca_absoluta", rival.EntityId);
        Assert.True(rival.HasAbsoluteSentence(loop.CurrentTick));

        // Tenta purificar com Corrente Curativa (CleanseDebuffs = true) — mesmo removendo silêncio manualmente para testar o passo de cleanse!
        rival.ZetsuSilencedUntilTick = 0;
        Cast(loop, rival, "escarlate_corrente_cura", rival.EntityId);
        Assert.True(rival.HasAbsoluteSentence(loop.CurrentTick), "Sentenca Absoluta NAO pode ser purificada por skills de cleanse!");
    }

    [Fact]
    public void Skill12_VeilOfNonexistence_LeaksZeroAoiPacketsToOtherPlayers_AndPreventsMonsterAggro()
    {
        var (loop, archon, boss, _, _) = CreateArchonArena();
        var observer = new LiveActorState
        {
            EntityId = 170, CharacterId = "obs_stealth", Name = "Observador Stealth", Level = 80,
            Hp = 10_000, MaxHp = 10_000, DetectionSenseUntilTick = 99_999, DetectionRadiusSqm = 20
        };
        loop.TrySpawnActor(observer, new TileCoord(0, 2, 0), baseStepTicks: 4);
        loop.Grid.TryTeleportEntity(boss.EntityId, new TileCoord(1, 0, 0));

        // Ativa Véu do Inexistente
        Cast(loop, archon, "arconte_veu_inexistente");
        Assert.True(archon.ArchonTrueInvisibilityActive);

        // Move o Arconte e checa que ZERO pacotes de movimento/spawn do Arconte são enviados ao observador e boss não dá aggro!
        boss.LockedTargetEntityId = 0;
        var leakedPackets = new List<IWirePacket>();
        for (var s = 0; s < 5; s++)
        {
            loop.EnqueueIntent(archon.EntityId, new MoveStepIntentPacket(GridDirection.West, (uint)(s + 1)));
            var outbox = loop.StepSingleTick();
            foreach (var env in outbox)
            {
                if (env.TargetEntityId != observer.EntityId) continue;
                if ((env.Packet is EntityStepPacket st && st.EntityId == archon.EntityId) ||
                    (env.Packet is EntitySpawnPacket sp && sp.EntityId == archon.EntityId) ||
                    (env.Packet is ActorAuraAndChannelSyncPacket au && au.EntityId == archon.EntityId))
                {
                    leakedPackets.Add(env.Packet);
                }
            }
        }
        Assert.Empty(leakedPackets);
        Assert.NotEqual(archon.EntityId, boss.LockedTargetEntityId);
    }

    [Fact]
    public void Skill13_SovereignWill_LocksHumanPlayerInputs_AndFreesWhenAssignedTargetDies()
    {
        var (loop, archon, boss, enemyB, enemyC) = CreateArchonArena();
        // Remove monstros para controlar exclusivamente os 2 players rivais
        loop.DespawnActor(boss.EntityId, []);
        loop.DespawnActor(enemyB.EntityId, []);
        loop.DespawnActor(enemyC.EntityId, []);

        var p1 = new LiveActorState
        {
            EntityId = 180, CharacterId = "pvp_p1", Name = "Player 1", Level = 80,
            Hp = 50_000, MaxHp = 50_000, BaseAttackPower = 300
        };
        var p2 = new LiveActorState
        {
            EntityId = 181, CharacterId = "pvp_p2", Name = "Player 2", Level = 80,
            Hp = 50_000, MaxHp = 50_000, BaseAttackPower = 300
        };
        loop.TrySpawnActor(p1, new TileCoord(2, 0, 0), baseStepTicks: 4);
        loop.TrySpawnActor(p2, new TileCoord(4, 0, 0), baseStepTicks: 4);

        Cast(loop, archon, "arconte_vontade_soberana");
        Assert.True(p1.IsUnderSovereignWill);
        Assert.Equal(p2.EntityId, p1.SovereignWillAssignedTargetId);

        // Player controlado tenta trocar mira para o Arconte e fugir para Oeste -> bloqueado!
        var p1PosBefore = loop.Grid.GetEntity(p1.EntityId)!.Position;
        loop.EnqueueIntent(p1.EntityId, new SetTargetIntentPacket(archon.EntityId));
        loop.EnqueueIntent(p1.EntityId, new MoveStepIntentPacket(GridDirection.West, 1));
        loop.StepSingleTick();

        Assert.Equal(p2.EntityId, p1.LockedTargetEntityId);
        Assert.True(loop.Grid.GetEntity(p1.EntityId)!.Position.X >= p1PosBefore.X, "Player sob Vontade Soberana nao pode fugir para longe do alvo designado!");

        // Quando o alvo designado (p2) morre, p1 é libertado imediatamente no tick seguinte!
        p2.Hp = 0;
        loop.StepSingleTick();
        Assert.False(p1.IsUnderSovereignWill);
    }

    [Fact]
    public void Skill18_TimeZero_AccumulatesDamageWhileFrozen_AndDetonatesAllAtOnceOnExpiry()
    {
        var (loop, archon, boss, _, _) = CreateArchonArena();
        var hpBefore = boss.Hp;

        Cast(loop, archon, "arconte_tempo_zero");
        Assert.True(loop.IsWorldArchonTimeStopActive);

        // Ataca o boss durante Tempo Zero com Chuva de Dragões
        Cast(loop, archon, "arconte_chuva_dragoes");
        for (var t = 0; t < 30; t++)
            loop.StepSingleTick();

        // Enquanto o tempo está parado, HP NÃO desce, mas dano fica acumulado!
        Assert.Equal(hpBefore, boss.Hp);
        Assert.True(boss.TimeStopAccumulatedDamage > 0, "Dano durante Tempo Zero deveria acumular em TimeStopAccumulatedDamage!");

        // Desliga Chuva de Dragões antes do fim e avança até o fim dos 15s (300 ticks)
        Cast(loop, archon, "arconte_chuva_dragoes");
        var accumulated = boss.TimeStopAccumulatedDamage;
        for (var t = 0; t < 280; t++)
            loop.StepSingleTick();

        Assert.False(loop.IsWorldArchonTimeStopActive);
        Assert.Equal(0, boss.TimeStopAccumulatedDamage);
        Assert.True(boss.Hp <= Math.Max(0, hpBefore - accumulated), "Dano acumulado deveria detonar de uma vez ao terminar Tempo Zero!");
    }

    [Fact]
    public void Skill19_Reversal_RevivesDeadAlly_DespawnsEnemySummon_AndShiftRewindsSelfPosition()
    {
        var (loop, archon, boss, _, _) = CreateArchonArena();
        archon.PartyId = "party_origin";
        var ally = new LiveActorState
        {
            EntityId = 190, CharacterId = "ally_hero", Name = "Aliado", PartyId = "party_origin", Level = 80,
            Hp = 5000, MaxHp = 5000, PrimaryResource = 500, MaxPrimaryResource = 500, HomeSpawn = new TileCoord(-10, -10, 0)
        };
        var enemySummon = new LiveActorState
        {
            EntityId = 191, CharacterId = "enemy_sum", Name = "Invocacao Inimiga", IsSummon = true, OwnerEntityId = boss.EntityId,
            Level = 60, Hp = 10_000, MaxHp = 10_000, SummonExpiresAtTick = 99_999
        };
        loop.TrySpawnActor(ally, new TileCoord(2, 2, 0), baseStepTicks: 4);

        // Grava histórico por 10 ticks
        for (var t = 0; t < 10; t++)
            loop.StepSingleTick();
        var archonInitialPos = loop.Grid.GetEntity(archon.EntityId)!.Position;
        var allyDeathPos = loop.Grid.GetEntity(ally.EntityId)!.Position;

        // Invocação inimiga nasce agora (<10s), aliado morre e vai para o templo, e Arconte se move para (8, 0, 0)
        enemySummon.SummonCreatedAtTick = loop.CurrentTick;
        loop.TrySpawnActor(enemySummon, new TileCoord(4, 2, 0), baseStepTicks: 4);
        // Mata o aliado usando dano do boss (dispara HandleActorDeath + respawn no templo!)
        ally.Hp = 1;
        loop.Grid.TryTeleportEntity(boss.EntityId, new TileCoord(2, 1, 0));
        boss.LockedTargetEntityId = ally.EntityId;
        for (var t = 0; t < 15 && loop.Grid.GetEntity(ally.EntityId)!.Position == allyDeathPos; t++)
            loop.StepSingleTick();

        var movedArchonPos = new TileCoord(8, 0, 0);
        Assert.True(loop.Grid.TryTeleportEntity(archon.EntityId, movedArchonPos));

        // Reversão normal (sem Shift): revive aliado na posição de batalha, desfaz invocação inimiga, MAS mantém posição do Arconte!
        Cast(loop, archon, "arconte_reversao");
        Assert.DoesNotContain(loop.GetActorsSnapshot(), a => a.EntityId == enemySummon.EntityId);
        Assert.True(loop.Grid.GetEntity(ally.EntityId)!.Position.ChebyshevDistance2D(allyDeathPos) <= 2);
        Assert.Equal(movedArchonPos, loop.Grid.GetEntity(archon.EntityId)!.Position);

        // Reversão com Shift (TimeReversalWithSelfPosition): volta também a posição do próprio Arconte!
        loop.EnqueueIntent(archon.EntityId, new ArchonSubSkillIntentPacket(ArchonSubActionKind.TimeReversalWithSelfPosition, 0));
        loop.StepSingleTick();
        Assert.Equal(archonInitialPos, loop.Grid.GetEntity(archon.EntityId)!.Position);
    }

    [Fact]
    public void Skill1_WorksWithoutAssembledTree_RestoresStatsOnToggleOff_And_Skill8ClonesCastSkills_And_DomainTrapsEnemies()
    {
        var (loop, archon, boss, _, _) = CreateArchonArena();

        // Skill 1 funciona mesmo sem AssembledTree e desliga limpamente restaurando stats normais
        archon.AssembledTree = null;
        Cast(loop, archon, "arconte_fonte_inesgotavel");
        Assert.True(archon.ArchonInfiniteStatsActive);
        Assert.Equal(9_999_999, archon.MaxHp);
        Assert.Equal(9_999_999, archon.BaseAttackPower);

        Cast(loop, archon, "arconte_fonte_inesgotavel");
        Assert.False(archon.ArchonInfiniteStatsActive);
        Assert.True(archon.BaseAttackPower < 9_999_999, "Desligar Fonte Inesgotavel deve restaurar BaseAttackPower abaixo do cap!");

        // Skill 8: Clones atacam/usam skills em combate sem custo
        var bossHp0 = boss.Hp;
        Cast(loop, archon, "arconte_legiao_reflexos");
        for (var t = 0; t < 40; t++)
            loop.StepSingleTick();
        Assert.True(boss.Hp < bossHp0, "Clones da Legiao dos Reflexos deveriam causar dano/skills no boss!");

        // Skill 6: Barreira fechada impede inimigo dentro do domínio de sair caminhando para fora do perímetro,
        // mas permite o próprio Arconte circular livremente!
        Cast(loop, archon, "arconte_dominio_panteao");
        loop.Grid.TryTeleportEntity(boss.EntityId, new TileCoord(12, 0, 0)); // exatamente na borda interna do raio 12
        var posInside = loop.Grid.GetEntity(boss.EntityId)!.Position;
        loop.EnqueueIntent(boss.EntityId, new MoveStepIntentPacket(GridDirection.East, 1)); // tenta sair para X=13 (fora da barreira)
        loop.StepSingleTick();
        Assert.Equal(posInside, loop.Grid.GetEntity(boss.EntityId)!.Position);

        // Próprio Arconte consegue sair livremente da borda do seu Panteão Absoluto!
        loop.Grid.TryTeleportEntity(archon.EntityId, new TileCoord(12, 1, 0));
        loop.EnqueueIntent(archon.EntityId, new MoveStepIntentPacket(GridDirection.East, 2));
        loop.StepSingleTick();
        Assert.Equal(new TileCoord(13, 1, 0), loop.Grid.GetEntity(archon.EntityId)!.Position);
    }

    [Fact]
    public void Skill5_PrimordialMycelium_OnlyInfectsAfterKilling_AndHuntsDistantTargetsAroundWalls()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var (pak, _, _) = ApprovalPipeline.ApproveAndCompile(payload);
        var store = new HotReloadContentStore(ContentBundleCompiler.LoadFromBundleBytes(pak, revision: 1));
        var grid = new WorldGrid3D();
        for (var y = -10; y <= 10; y++)
            for (var x = -5; x <= 60; x++)
                grid.SetTerrain(new TileCoord(x, y, 0), TerrainTileKind.Grass);
        // Parede larga bloqueando o caminho direto em X=20 (obriga A* a contornar!)
        for (var y = -4; y <= 4; y++)
            grid.SetTerrain(new TileCoord(20, y, 0), TerrainTileKind.StoneWall);

        var loop = new AuthoritativeWorldLoop(store, grid) { EnforceTreeSkillUnlock = false };
        var archon = new LiveActorState
        {
            EntityId = 100, CharacterId = "archon_hunt", Name = "Arconte", Level = 100,
            Hp = 5000, MaxHp = 5000, PrimaryResource = 500, MaxPrimaryResource = 500, BaseAttackPower = 150
        };
        var host = new LiveActorState
        {
            EntityId = 200, CharacterId = "host_start", Name = "Hospedeiro", IsMonster = true, Level = 50,
            Hp = 50_000, MaxHp = 50_000, BaseAttackPower = 2_000, HomeSpawn = new TileCoord(2, 0, 0)
        };
        var farEnemy = new LiveActorState
        {
            EntityId = 201, CharacterId = "far_enemy", Name = "Alvo Distante", IsMonster = true, Level = 50,
            Hp = 15_000, MaxHp = 15_000, BaseAttackPower = 80, HomeSpawn = new TileCoord(52, 0, 0)
        };

        loop.TrySpawnActor(archon, new TileCoord(0, 0, 0), baseStepTicks: 4);
        loop.TrySpawnActor(host, new TileCoord(2, 0, 0), baseStepTicks: 4);
        loop.TrySpawnActor(farEnemy, new TileCoord(52, 0, 0), baseStepTicks: 4);
        loop.InitializeCharacterVocationAndTree(archon, "guerreiro", ["ind_arconte_origem"], treeSeed: 777UL);

        var xpBefore = archon.Xp;
        var lvlBefore = archon.Level;
        Cast(loop, archon, "arconte_micelio_primordial", host.EntityId);
        Assert.True(host.IsMyceliumInfected);

        // Enquanto farEnemy está vivo (mesmo quando host encosta nele), NÃO deve virar infectado antes de morrer!
        var sawAliveAdjacentNotInfected = false;
        var convertedAfterKill = false;
        for (var t = 0; t < 450; t++)
        {
            loop.StepSingleTick();
            if (farEnemy.Hp > 0)
            {
                Assert.False(farEnemy.IsMyceliumInfected, "Inimigo vivo NAO pode ser infectado antes de morrer!");
                var hPos = loop.Grid.GetEntity(host.EntityId)?.Position;
                var fPos = loop.Grid.GetEntity(farEnemy.EntityId)?.Position;
                if (hPos.HasValue && fPos.HasValue && hPos.Value.ChebyshevDistance2D(fPos.Value) <= 2)
                    sawAliveAdjacentNotInfected = true;
            }
            else if (loop.GetActorsSnapshot().Any(a => a.IsMyceliumInfected && a.EntityId != host.EntityId))
            {
                convertedAfterKill = true;
                break;
            }
        }

        Assert.True(sawAliveAdjacentNotInfected, "Infectado deveria contornar a parede, atravessar 50 SQMs e alcançar o inimigo distante!");
        Assert.True(convertedAfterKill, "Apos matar o inimigo distante, ele deveria renascer como criatura infectada!");
        Assert.True(archon.Xp > xpBefore || archon.Level > lvlBefore, "Abate do infectado deve conceder XP ao Arconte!");
    }

    [Fact]
    public void RespecTree_WipesAllPoraoIsaacRelicsBuffsRangeAndArchonEffectsCompletely()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var (pak, _, _) = ApprovalPipeline.ApproveAndCompile(payload);
        var content = ContentBundleCompiler.LoadFromBundleBytes(pak, revision: 1);
        var (loop, archon, _, _, _) = CreateArchonArena();

        // Monta árvore com Porão (Isaac) + Arconte da Origem e aloca nós
        Assert.True(loop.InitializeCharacterVocationAndTree(
            archon,
            "guerreiro",
            ["ind_porao_lagrimas", "ind_arconte_origem", "ind_infinito_espacial", "ind_santuario_cortes", "ind_punho_divergente", "ind_relampago_veloz"],
            treeSeed: 2027UL));
        archon.Gold = 500_000;
        foreach (var node in archon.AssembledTree!.NodesById.Values.Take(10))
            archon.AllocatedTreeNodes.Add(node.NodeId);
        // Aloca nós do Porão e do Arconte para ter skills + passivas ativas
        foreach (var node in archon.AssembledTree.NodesById.Values.Where(n => n.GrantedSkillId is "porao_lagrimas_base" or "porao_sala_tesouro" or "arconte_fonte_inesgotavel" or "arconte_existencia_inviolavel"))
            archon.AllocatedTreeNodes.Add(node.NodeId);

        // Ativa relíquias do Porão, toggle gerador do Porão, alcance ranged, buffs do Arconte, invocações e hotbar/auto-combat
        Cast(loop, archon, "porao_sala_tesouro");
        loop.GrantNextPoraoRelicFifo(archon, content, []);
        loop.GrantNextPoraoRelicFifo(archon, content, []);
        archon.PoraoExtraLivesRemaining = 3;
        archon.AutoAttackRangeSqm = 8;
        Cast(loop, archon, "arconte_fonte_inesgotavel");
        Cast(loop, archon, "arconte_existencia_inviolavel");
        Cast(loop, archon, "arconte_bencao_panteoes");
        Cast(loop, archon, "arconte_portoes_criacao");
        archon.SavedHotbarSlots.Add(new HotbarSlotWireEntry(0, 0, "arconte_fonte_inesgotavel", 49));
        archon.AutoCombatConfig = archon.AutoCombatConfig with { SkillPriorityOrder = ["arconte_portoes_criacao"] };

        Assert.NotEmpty(archon.PoraoRelics);
        Assert.True(archon.ArchonInfiniteStatsActive);
        Assert.True(archon.ArchonInviolableActive);

        // Executa Respec da Skill Tree!
        loop.EnqueueIntent(archon.EntityId, new RespecTreeIntentPacket());
        loop.StepSingleTick();

        // Personagem deve ficar 100% LIMPO — zero buffs, zero relíquias do Isaac, zero toggles, zero skills, zero invocações!
        Assert.Empty(archon.AllocatedTreeNodes);
        Assert.Empty(archon.UnlockedTreeSkillIds);
        Assert.Empty(archon.EquippedReactiveSkillIds);
        Assert.Empty(archon.ActiveSustainedToggles);
        Assert.Empty(archon.PoraoRelics);
        Assert.Equal(0, archon.PoraoExtraLivesRemaining);
        Assert.Equal(1, archon.AutoAttackRangeSqm);
        Assert.False(archon.ArchonInfiniteStatsActive);
        Assert.False(archon.ArchonInviolableActive);
        Assert.False(archon.ArchonSubmissionAuraActive);
        Assert.False(archon.ArchonSixPathsActive);
        Assert.False(archon.ArchonDragonDiveActive);
        Assert.False(archon.ArchonTrueInvisibilityActive);
        Assert.False(archon.ArchonEternalFlameAuraActive);
        Assert.Equal(0UL, archon.ArchonPantheonBlessingUntilTick);
        Assert.Equal(0, archon.ShieldHp);
        Assert.Equal(0UL, archon.AnimeZoneUntilTick);
        Assert.True(archon.BaseAttackPower < 9_999_999);
        Assert.DoesNotContain(loop.GetActorsSnapshot(), a => a.IsSummon && a.OwnerEntityId == archon.EntityId);
        Assert.All(archon.SavedHotbarSlots, s => Assert.True(string.IsNullOrEmpty(s.TargetId)));
        Assert.Empty(archon.AutoCombatConfig.SkillPriorityOrder);
    }

    [Fact]
    public void Skill20_BigBang_KillsOffScreenAndOtherFloorEnemies_GrantsFullXpAndLoot_AndDoesNotFreeze()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var (pak, _, _) = ApprovalPipeline.ApproveAndCompile(payload);
        var content = ContentBundleCompiler.LoadFromBundleBytes(pak, revision: 1);
        var store = new HotReloadContentStore(content);
        var grid = new WorldGrid3D();
        for (var y = -10; y <= 90; y++)
            for (var x = -10; x <= 90; x++)
            {
                grid.SetTerrain(new TileCoord(x, y, 0), TerrainTileKind.Grass);
                grid.SetTerrain(new TileCoord(x, y, -1), TerrainTileKind.DungeonFloor);
            }

        var loop = new AuthoritativeWorldLoop(store, grid) { EnforceTreeSkillUnlock = false };
        var archon = new LiveActorState
        {
            EntityId = 100, CharacterId = "archon_bb", Name = "Arconte", Level = 100,
            Hp = 5000, MaxHp = 5000, PrimaryResource = 500, MaxPrimaryResource = 500, BaseAttackPower = 150, Gold = 0
        };
        loop.TrySpawnActor(archon, new TileCoord(0, 0, 0), baseStepTicks: 4);
        loop.InitializeCharacterVocationAndTree(archon, "guerreiro", ["ind_arconte_origem"], treeSeed: 9001UL);

        // Escolhe um monstro real do catálogo que dá ouro/loot!
        var monsterTmpl = content.Monsters.Values.First(m => m.MaxGoldDrop > 0);
        // Spawna inimigos na tela, MUITO fora da tela (80, 75, 0) e em OUTRO ANDAR Z=-1 (50, 50, -1)!
        Assert.True(loop.SpawnMonsterFromTemplate(monsterTmpl.Id, new TileCoord(4, 0, 0)));
        Assert.True(loop.SpawnMonsterFromTemplate(monsterTmpl.Id, new TileCoord(80, 75, 0)));
        Assert.True(loop.SpawnMonsterFromTemplate(monsterTmpl.Id, new TileCoord(82, 76, 0)));
        Assert.True(loop.SpawnMonsterFromTemplate(monsterTmpl.Id, new TileCoord(50, 50, -1)));
        Assert.True(loop.SpawnMonsterFromTemplate(monsterTmpl.Id, new TileCoord(52, 50, -1)));

        var xp0 = archon.Xp;
        var lvl0 = archon.Level;
        var gold0 = archon.Gold;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        Cast(loop, archon, "arconte_juizo_final_big_bang");
        sw.Stop();

        // TODOS os monstros do mapa inteiro (na tela, fora da tela e em Z=-1) morreram!
        Assert.DoesNotContain(loop.GetActorsSnapshot(), a => a.IsMonster && !a.IsTrainingDummy && a.Hp > 0);
        // Concedeu XP e Ouro/Loot de todos eles!
        Assert.True(archon.Xp > xp0 || archon.Level > lvl0, "Big Bang deve conceder XP de todos os inimigos mortos!");
        Assert.True(archon.Gold > gold0, "Big Bang deve conceder ouro/loot inclusive dos inimigos fora da tela!");
        // Zero travamento e personagem continua se movendo livremente imediatamente após!
        Assert.True(sw.ElapsedMilliseconds < 500, $"Big Bang demorou {sw.ElapsedMilliseconds}ms!");
        loop.EnqueueIntent(archon.EntityId, new MoveStepIntentPacket(GridDirection.East, 1));
        loop.StepSingleTick();
        Assert.Equal(new TileCoord(1, 0, 0), loop.Grid.GetEntity(archon.EntityId)!.Position);
    }

    [Fact]
    public void AutoCombat_WithArchonZeroCooldownSkills_NeverSpamsOrTogglesOff_AndCapsEntitiesSafely()
    {
        var (loop, archon, boss, _, _) = CreateArchonArena();
        boss.MaxHp = 500_000_000;
        boss.Hp = 500_000_000;
        archon.LockedTargetEntityId = boss.EntityId;
        loop.EnqueueIntent(archon.EntityId, new UpdateAutoCombatConfigIntentPacket(
            archon.AutoCombatConfig with
            {
                AutoCombatEnabled = true,
                SkillPriorityOrder = ["arconte_fonte_inesgotavel", "arconte_portoes_criacao", "arconte_juizo_ceus"]
            }));

        for (var t = 0; t < 80; t++)
            loop.StepSingleTick();

        // Toggle não foi desligado em loop pelo Auto-Combat, e entidades respeitam teto seguro anti-freeze!
        Assert.True(archon.ArchonInfiniteStatsActive);
        Assert.True(loop.GetActorsSnapshot().Count(a => a.IsArchonCreationCreature && a.OwnerEntityId == archon.EntityId) <= 25);
        Assert.True(loop.ActiveArchonHeavensJudgments.Count <= 5);
    }

    [Fact]
    public void InfiniteWorldV3_With400PlusActors_Skill8ClonesActAutonomously_And_BigBangKillsInactiveFloorMonsters()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(DataDir);
        var (pak, _, _) = ApprovalPipeline.ApproveAndCompile(payload);
        var content = ContentBundleCompiler.LoadFromBundleBytes(pak, revision: 1);
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, new WorldGrid3D()) { EnforceTreeSkillUnlock = false };
        loop.EnableInfiniteWorldV3(0);

        // Escolhe um monstro real vivo em Z=0 fora de PZ no Mundo Infinito v3!
        var liveMonstersBefore = loop.GetActorsSnapshot().Where(a => a.IsMonster && !a.IsTrainingDummy && a.Hp > 0).ToList();
        Assert.True(liveMonstersBefore.Count > 350, $"Mundo Infinito v3 deveria ter >350 monstros carregados (teve {liveMonstersBefore.Count}).");
        var nearTarget = liveMonstersBefore.First(m =>
            loop.Grid.GetEntity(m.EntityId) is { } mb && mb.Position.Z == 0 && !loop.Grid.IsProtectionZone(mb.Position));
        var targetPos = loop.Grid.GetEntity(nearTarget.EntityId)!.Position;
        nearTarget.MaxHp = 500_000;
        nearTarget.Hp = 500_000;

        var archonSpawn = StarterRegionMapBuilder.FindFreeSpawnNear(loop.Grid, new TileCoord(targetPos.X - 3, targetPos.Y, 0), 1, 1);
        var archon = new LiveActorState
        {
            EntityId = 100, CharacterId = "archon_v3", Name = "Arconte V3", Level = 100,
            Hp = 5000, MaxHp = 5000, PrimaryResource = 500, MaxPrimaryResource = 500, BaseAttackPower = 150, Gold = 0
        };
        Assert.True(loop.TrySpawnActor(archon, archonSpawn, baseStepTicks: 4));
        loop.InitializeCharacterVocationAndTree(archon, "guerreiro", ["ind_arconte_origem"], treeSeed: 4444UL);

        // 1. Sem o Arconte travar alvo nenhum, invoca Skill 8 (Legião dos Reflexos): os 5 clones devem se mover e atacar SOZINHOS!
        archon.LockedTargetEntityId = 0;
        var nearHp0 = nearTarget.Hp;
        Cast(loop, archon, "arconte_legiao_reflexos");
        var clones = loop.GetActorsSnapshot().Where(a => a.IsArchonReflectionClone && a.OwnerEntityId == archon.EntityId).ToList();
        Assert.Equal(5, clones.Count);

        for (var t = 0; t < 45; t++)
            loop.StepSingleTick();

        Assert.True(nearTarget.Hp < nearHp0 || clones.Any(c => c.LockedTargetEntityId != 0),
            "No Mundo Infinito v3 (>350 atores), clones da Legiao dos Reflexos devem adquirir alvo e atacar sozinhos!");

        // 2. Big Bang mata TODOS os monstros do Mundo Infinito v3 (em Z=0 e em TODOS os andares subterraneos Z<0) e concede XP + Ouro sem travar!
        var xp0 = archon.Xp;
        var lvl0 = archon.Level;
        var gold0 = archon.Gold;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Cast(loop, archon, "arconte_juizo_final_big_bang");
        sw.Stop();

        Assert.DoesNotContain(loop.GetActorsSnapshot(), a => a.IsMonster && !a.IsTrainingDummy && a.Hp > 0);
        Assert.True(archon.Xp > xp0 || archon.Level > lvl0);
        Assert.True(archon.Gold > gold0);
        Assert.True(sw.ElapsedMilliseconds < 500, $"Big Bang no Mundo Infinito v3 demorou {sw.ElapsedMilliseconds}ms!");
    }
}
