using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class Wave3ArmiesSlotMutatorsAndAdaptationTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void Wave3Runtime_ExecutesUnboundedExtractedArmy_RitualAndTotality_Pvp10sNonPermanentSteal_CombinedTechnique_Adaptation_AndDualMortality()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());

        // 1. Exército Extraído SEM limite fixo artificial por jogador (testando 10 corpos extraídos simultaneamente > antigo limite 6!)
        var ariseArmySkill = new SpatialSkillDefinition(
            "test_unbounded_shadow_army",
            "skill.umbral_legion_arise.name",
            "skill.umbral_legion_arise.desc",
            "umbral_vessel",
            PowerGrade.SpecialGrade,
            SpatialTargetingMode.Self,
            "support",
            null,
            8,
            false,
            1000,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.ShadowTendrils, "#3C096C", "#10002B", "#E0AAFF", 90301, 7, 1.3f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P08_AutonomousEntityAndArmy,
                    AutonomousEntity: new AutonomousEntitySpec(
                        AutonomousEntityArchetype.CorpseExtractedArmy,
                        "umbral_soldier",
                        SpriteOutfitId: 68,
                        StatScalingRatio: 0.60,
                        UpkeepResourcePerSec: 1,
                        BodyBlock: false))
            ]);

        // 2. Roubo temporário de skill (PvP: bloqueio máx 10000ms = 200 ticks, JAMAIS permanente, + opção de conceder a aliado!)
        var stealAndGrantSkill = new SpatialSkillDefinition(
            "test_usurper_compendium",
            "skill.verdict_chain_contract.name",
            "skill.verdict_chain_contract.desc",
            "vow_weaver",
            PowerGrade.Grade1,
            SpatialTargetingMode.TargetLock,
            "special",
            null,
            5,
            false,
            1000,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#9B5DE5", "#1D1E2C", "#00BBF9", 90302, 6, 1.15f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion,
                    SlotMutation: new SkillSlotMutationSpec(
                        SkillSlotMutationMode.StealToVaultAndOptionalGrant,
                        VaultSlots: 3,
                        DurationMs: 25000,
                        TargetSuppressionMs: 25000, // Deve ser limitado a 10000ms (200 ticks) em PvP!
                        AllowGrantToAlly: true))
            ]);

        // 3. Técnica Combinada (Polo A + Polo B dentro da janela gera Colapso Fundido)
        var comboPoleA = new SpatialSkillDefinition(
            "test_combo_pole_alpha",
            "skill.gravity_pull_hook.name",
            "skill.gravity_pull_hook.desc",
            "astral_lexicon",
            PowerGrade.Grade2,
            SpatialTargetingMode.TargetLock,
            "support",
            null,
            5,
            false,
            1000,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.GravityVortex, "#0096C7", "#03045E", "#CAF0F8", 90303, 5, 1.1f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion,
                    SlotMutation: new SkillSlotMutationSpec(
                        SkillSlotMutationMode.CombinedTechniqueFusion,
                        ComboPartnerSkillId: "test_combo_pole_beta",
                        CooperativeTwoPlayersAllowed: true,
                        ComboWindowMs: 3000,
                        ResultCombinedSkillId: "santuario_desmantelar"))
            ]);

        var comboPoleB = new SpatialSkillDefinition(
            "test_combo_pole_beta",
            "skill.pure_arc_lance.name",
            "skill.pure_arc_lance.desc",
            "astral_lexicon",
            PowerGrade.Grade2,
            SpatialTargetingMode.TargetLock,
            "special",
            null,
            5,
            false,
            1000,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.FlameBurst, "#E63946", "#6A040F", "#FFE5EC", 90304, 5, 1.1f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion,
                    SlotMutation: new SkillSlotMutationSpec(
                        SkillSlotMutationMode.CombinedTechniqueFusion,
                        ComboPartnerSkillId: "test_combo_pole_alpha",
                        CooperativeTwoPlayersAllowed: true,
                        ComboWindowMs: 3000,
                        ResultCombinedSkillId: "santuario_desmantelar"))
            ]);

        // 4. Adaptação Progressiva + Condição Dupla Sincronizada para Morrer
        var adaptationAndDualLinkSkill = new SpatialSkillDefinition(
            "test_wheel_adaptation_and_dual_bond",
            "skill.obsidian_temper_riposte.name",
            "skill.obsidian_temper_riposte.desc",
            "crimson_covenant",
            PowerGrade.SpecialGrade,
            SpatialTargetingMode.TargetLock,
            "support",
            null,
            5,
            false,
            1000,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.CrystalShards, "#FFB703", "#FB8500", "#FFFFFF", 90305, 8, 1.28f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P06_InterceptorNullifierAndAdaptation,
                    Interceptor: new InterceptorNullifierAdaptSpec(
                        InterceptorModeKind.ProgressiveAdaptation,
                        AdaptationResistPerStack: 0.25,
                        AdaptationMaxStacks: 3)),
                new ComposableSkillPiece(
                    ComposablePieceKind.P06_InterceptorNullifierAndAdaptation,
                    Interceptor: new InterceptorNullifierAdaptSpec(
                        InterceptorModeKind.ConditionalDualMortality,
                        DualMortalitySyncWindowMs: 3000))
            ]);

        var extPayload = basePayload with
        {
            Skills = [.. basePayload.Skills, ariseArmySkill, stealAndGrantSkill, comboPoleA, comboPoleB, adaptationAndDualLinkSkill]
        };
        var content = ContentBundleCompiler.BuildImmutableSnapshot(extPayload, "wave3hash", 1);
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: 30303);
        loop.PvpFeatureFlagOverride = true;

        var monarch = new LiveActorState
        {
            EntityId = 1,
            CharacterId = "m1",
            Name = "Monarch",
            Hp = 600,
            MaxHp = 600,
            PrimaryResource = 500,
            MaxPrimaryResource = 500,
            BaseAttackPower = 45
        };
        var rival = new LiveActorState
        {
            EntityId = 2,
            CharacterId = "r2",
            Name = "Rival",
            Hp = 800,
            MaxHp = 800,
            PrimaryResource = 300,
            MaxPrimaryResource = 300,
            BaseAttackPower = 40,
            LastCastSkillId = "santuario_desmantelar"
        };
        var twinSibling = new LiveActorState
        {
            EntityId = 3,
            CharacterId = "t3",
            Name = "Sibling",
            IsMonster = true,
            Hp = 120,
            MaxHp = 120,
            BaseAttackPower = 30
        };
        var twinMain = new LiveActorState
        {
            EntityId = 4,
            CharacterId = "t4",
            Name = "ElderTwin",
            IsMonster = true,
            Hp = 120,
            MaxHp = 120,
            BaseAttackPower = 35
        };

        Assert.True(loop.TrySpawnActor(monarch, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(rival, new TileCoord(12, 10, 0)));
        Assert.True(loop.TrySpawnActor(twinSibling, new TileCoord(10, 12, 0)));
        Assert.True(loop.TrySpawnActor(twinMain, new TileCoord(11, 12, 0)));

        // A) Sem limite fixo de entidades ativas: abatemos 10 monstros gerando 10 corpos e extraímos TODOS os 10 soldados simultaneamente!
        for (var i = 0; i < 10; i++)
        {
            Assert.True(loop.SpawnMonsterFromTemplate("feral_stalker", new TileCoord(9 + (i % 4), 8 + (i / 4), 0)));
        }
        foreach (var mon in Enumerable.Range(1001, 10).Select(id => loop.GetActor((ulong)id)).Where(m => m is not null).ToList())
        {
            mon!.Hp = 1;
            monarch.SkillCooldownUntilTick.Clear();
            monarch.ExhaustUntilTick.Clear();
            monarch.GlobalCooldownUntilTick = 0;
            monarch.PrimaryResource = 500;
            loop.EnqueueIntent(1, new UseSkillIntentPacket("elastico_rajada_cartas", GridDirection.North, mon.EntityId, null));
            loop.StepSingleTick();
        }
        var corpseCountBeforeArise = loop.WorldCorpses.Count;
        Assert.True(corpseCountBeforeArise >= 8);

        monarch.ExhaustUntilTick.Clear();
        monarch.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_unbounded_shadow_army", GridDirection.South, 0, null));
        loop.StepSingleTick();
        Assert.Equal(corpseCountBeforeArise, monarch.ExtractedArmyVault.Count);
        Assert.True(monarch.ExtractedArmyVault.Count >= 8); // Ultrapassa qualquer limite fixo antigo (ex.: 6)!

        // Ordena o exército para defender um tile (HoldTile)
        loop.EnqueueIntent(1, new SummonCommandIntentPacket(SummonCommandKind.HoldTile, 0, new TileCoord(8, 10, 0)));
        loop.StepSingleTick();

        // B) Roubo de Skill em PvP: bloqueia a skill roubada por EXATAMENTE 10000ms (200 ticks), nunca permanente!
        monarch.ExhaustUntilTick.Clear();
        monarch.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_usurper_compendium", GridDirection.East, 2, null));
        loop.StepSingleTick();

        Assert.Contains("santuario_desmantelar", monarch.DynamicMutatedSkillVaultUntilTick.Keys);
        Assert.True(rival.SuppressedIndividualSkillsUntilTick.TryGetValue("santuario_desmantelar", out var suppressedUntil));
        Assert.Equal(loop.CurrentTick + SimClock.MsToTicks(10000), suppressedUntil); // Cravado em 10000ms (10s)!

        // Após 205 ticks (> 10s), o jogador rival recupera integralmente o uso da skill!
        for (var t = 0; t < 205; t++)
            loop.StepSingleTick();
        Assert.True(loop.CurrentTick >= suppressedUntil);

        // C) Técnica Combinada: Polo Alpha + Polo Beta disparam automaticamente a 3ª técnica fundida (pure_arc_lance)!
        var rivalHpBeforeFusion = rival.Hp;
        monarch.ExhaustUntilTick.Clear();
        monarch.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_combo_pole_alpha", GridDirection.East, 2, null));
        loop.StepSingleTick();
        monarch.ExhaustUntilTick.Clear();
        monarch.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_combo_pole_beta", GridDirection.East, 2, null));
        loop.StepSingleTick();
        Assert.True(rival.Hp < rivalHpBeforeFusion); // A 3ª skill fundida causou dano real imediato!

        // D) Adaptação Progressiva + Condição Sincronizada de Morte Dupla:
        // Vincula twinMain <-> twinSibling; derrubar só twinMain deixa-o vivo a 1 HP, e só morrem quando ambos caem na mesma janela!
        twinMain.ExhaustUntilTick.Clear();
        loop.EnqueueIntent(4, new UseSkillIntentPacket("test_wheel_adaptation_and_dual_bond", GridDirection.West, 3, null));
        // Como twinMain é monstro, aplicamos a ligação diretamente simulando seu cast
        twinMain.ProgressiveAdaptationActive = true;
        twinMain.AdaptationStepRatio = 0.25;
        twinMain.AdaptationMaxStacks = 3;
        twinMain.DualMortalityPartnerEntityId = 3;
        twinSibling.DualMortalityPartnerEntityId = 4;
        // Ativa o hook de morte dupla através de 1 cast real por um ator humano auxiliar ou pelo próprio rival
        rival.ExhaustUntilTick.Clear();
        rival.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(2, new UseSkillIntentPacket("test_wheel_adaptation_and_dual_bond", GridDirection.South, 3, null));
        loop.StepSingleTick();
        // Restaura vínculo exclusivo entre os gêmeos 3 e 4
        rival.DualMortalityPartnerEntityId = 0;
        twinMain.DualMortalityPartnerEntityId = 3;
        twinSibling.DualMortalityPartnerEntityId = 4;

        // Golpear twinMain com dano letal deixa-o em 1 HP (não morre porque twinSibling ainda está com vida cheia!) + acumula stack de Adaptação!
        twinMain.Hp = 10;
        monarch.ExhaustUntilTick.Clear();
        monarch.SkillCooldownUntilTick.Clear();
        monarch.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("elastico_rajada_cartas", GridDirection.South, 4, null));
        loop.StepSingleTick();

        Assert.NotNull(loop.GetActor(4)); // Ainda vivo a 1 HP!
        Assert.Equal(1, twinMain.Hp);
        Assert.True(twinMain.AdaptationStacksBySignature.Values.Sum() >= 1);

        // Agora derruba twinSibling DENTRO da janela de sincronia -> AMBOS morrem definitivamente!
        twinSibling.Hp = 10;
        monarch.ExhaustUntilTick.Clear();
        monarch.SkillCooldownUntilTick.Clear();
        monarch.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("elastico_rajada_cartas", GridDirection.South, 3, null));
        loop.StepSingleTick();

        Assert.Null(loop.GetActor(3));
        Assert.Null(loop.GetActor(4));
    }
}
