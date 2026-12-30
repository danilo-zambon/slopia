using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Xunit;

namespace Slopia.Tests;

public sealed class Wave2LoadoutRollLawControlTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void Wave2Runtime_ExecutesRouletteTemporaryBarLock_MutualBodySwap_SymmetricAreaLaw_InvertedControls_FormChain_AndCappedGrowth()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());

        // 1. Roleta ponderada no servidor que substitui a barra e trava re-sorteio até conjurar 1 vez (P10 + P07)
        var reaperRouletteSkill = new SpatialSkillDefinition(
            "test_reaper_roulette",
            "skill.verdict_chain_contract.name",
            "skill.verdict_chain_contract.desc",
            "vow_weaver",
            PowerGrade.Grade2,
            SpatialTargetingMode.Self,
            "support",
            null,
            0,
            false,
            1000,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#D90429", "#2B2D42", "#EDF2F4", 90201, 6, 1.15f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P10_ServerRollContractAndRuleDomain,
                    RollContractRule: new RollContractRuleDomainSpec(
                        WeightedOutcomes:
                        [
                            new WeightedRollOutcomeSpec("slot_scythe", 50, "scythe_bar", ["santuario_desmantelar"], 1.35, false),
                            new WeightedRollOutcomeSpec("slot_emergency", 5, "emergency_bar", ["elastico_rajada_cartas"], 1.60, true)
                        ],
                        RollModifier: RollModifierMode.BiasEmergencyWeight,
                        DurationMs: 12000))
            ]);

        // 2. Troca mútua de corpo, posição, aparência e barra (P07 MutualBodyAndBarSwap) com limite PvP
        var bodySwapSkill = new SpatialSkillDefinition(
            "test_mutual_body_swap",
            "skill.phantom_decoy_ambush.name",
            "skill.phantom_decoy_ambush.desc",
            "umbral_vessel",
            PowerGrade.Grade1,
            SpatialTargetingMode.TargetLock,
            "special",
            null,
            5,
            false,
            2000,
            0,
            15,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.ShadowTendrils, "#7209B7", "#3A0CA3", "#4CC9F0", 90202, 7, 1.2f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P07_LoadoutFormAndBodyOverride,
                    LoadoutOverride: new LoadoutFormOverrideSpec(
                        "soul_swap_state",
                        OverrideTargetScope.MutualBodyAndBarSwap,
                        DurationMs: 9000))
            ]);

        // 3. Inversão direcional de controles + Cadeia de Formas + Crescimento com teto (P11 + P12)
        var invertAndChainSkill = new SpatialSkillDefinition(
            "test_invert_and_chain",
            "skill.crimson_wave_slash.name",
            "skill.crimson_wave_slash.desc",
            "spirit_blade",
            PowerGrade.Grade2,
            SpatialTargetingMode.TargetLock,
            "attack",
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
            new SkillVisualSpec(ProceduralVfxArchetype.AuraPulse, "#F72585", "#480CA8", "#FFFFFF", 90203, 6, 1.25f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P11_ControllerOverrideAndFormChain,
                    ControllerChain: new ControllerAndFormChainSpec(ActorControlOverrideMode.InvertDirectionalControls, DurationMs: 8000)),
                new ComposableSkillPiece(
                    ComposablePieceKind.P11_ControllerOverrideAndFormChain,
                    ControllerChain: new ControllerAndFormChainSpec(ActorControlOverrideMode.SequentialFormChain, "blade_dance", MaxChainSteps: 4, ChainWindowMs: 4000, PotencyBonusPerChainStep: 0.25)),
                new ComposableSkillPiece(
                    ComposablePieceKind.P12_ProgressionEvolutionAndCap,
                    Progression: new ProgressionEvolutionSpec("muscle_repetitions", RequiredUsesOrFeats: 1, BonusPerTier: 0.20, HardBonusCap: 0.30))
            ]);

        // 4. Regra Imposta na Área simétrica (vale inclusive para o próprio conjurador!)
        var pacifismLawSkill = new SpatialSkillDefinition(
            "test_symmetric_pacifism_law",
            "skill.arcana_silence_decree.name",
            "skill.arcana_silence_decree.desc",
            "astral_lexicon",
            PowerGrade.Grade1,
            SpatialTargetingMode.Self,
            "domain",
            null,
            5,
            false,
            3000,
            0,
            15,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.DomainBarrier, "#FFD166", "#073B4C", "#FFFFFF", 90204, 8, 1.35f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.P10_ServerRollContractAndRuleDomain,
                    RollContractRule: new RollContractRuleDomainSpec(
                        AreaRuleAppliesToCaster: true,
                        AreaRuleLawTag: "pacifism_no_violence",
                        DurationMs: 5000))
            ]);

        var extPayload = basePayload with
        {
            Skills = [.. basePayload.Skills, reaperRouletteSkill, bodySwapSkill, invertAndChainSkill, pacifismLawSkill]
        };
        var content = ContentBundleCompiler.BuildImmutableSnapshot(extPayload, "wave2hash", 1);
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: 777);
        loop.PvpFeatureFlagOverride = true;

        var p1 = new LiveActorState
        {
            EntityId = 1,
            CharacterId = "p1",
            Name = "Reaper",
            OutfitId = 130,
            Hp = 40, // < 25% MaxHp -> favorece emergência na roleta!
            MaxHp = 250,
            PrimaryResource = 300,
            MaxPrimaryResource = 300,
            BaseAttackPower = 30
        };
        p1.BaseUnlockedSkillBar.AddRange(["santuario_desmantelar", "test_mutual_body_swap"]);

        var p2 = new LiveActorState
        {
            EntityId = 2,
            CharacterId = "p2",
            Name = "Duelist",
            OutfitId = 145,
            Hp = 1500,
            MaxHp = 1500,
            PrimaryResource = 300,
            MaxPrimaryResource = 300,
            BaseAttackPower = 28
        };
        p2.BaseUnlockedSkillBar.AddRange(["pure_arc_lance"]);

        Assert.True(loop.TrySpawnActor(p1, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(p2, new TileCoord(12, 10, 0)));

        // A) Roleta sorteia conjunto temporário e TRAVA a barra até usar a arma sorteada 1 vez!
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_reaper_roulette", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.True(p1.RestrictCastToOverrideBar);
        Assert.Single(p1.ActiveOverrideSkillIds);
        var rolledWeaponSkill = p1.ActiveOverrideSkillIds[0];

        // Tentar usar outra skill fora da barra sorteada é bloqueado!
        for (var t = 0; t < 25; t++)
            loop.StepSingleTick();
        var p2PosBeforeBlockedSwap = loop.Grid.GetEntity(2)!.Position;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_mutual_body_swap", GridDirection.East, 2, null));
        loop.StepSingleTick();
        Assert.Equal(p2PosBeforeBlockedSwap, loop.Grid.GetEntity(2)!.Position); // Bloqueado pela trava da roleta!

        // Ao usar a arma sorteada 1 vez, a trava da barra se desfaz!
        loop.EnqueueIntent(1, new UseSkillIntentPacket(rolledWeaponSkill, GridDirection.East, 2, null));
        for (var t = 0; t < 45; t++)
            loop.StepSingleTick();
        Assert.False(p1.RestrictCastToOverrideBar);

        // Limpa stack residual de transformação antes de testar troca de corpo
        p1.LoadoutOverrideStack.Clear();

        // B) Troca mútua de corpo/posição/aparência/barra respeita teto de 2500ms (50 ticks) de PvP e reverte intacta!
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_mutual_body_swap", GridDirection.East, 2, null));
        loop.StepSingleTick();
        Assert.Equal(new TileCoord(12, 10, 0), loop.Grid.GetEntity(1)!.Position);
        Assert.Equal(new TileCoord(10, 10, 0), loop.Grid.GetEntity(2)!.Position);
        Assert.Equal((ushort)145, p1.OutfitId);
        Assert.Equal((ushort)130, p2.OutfitId);

        for (var t = 0; t < 55; t++) // > 2500ms (teto PvP!), embora a skill declarasse 9000ms!
            loop.StepSingleTick();
        Assert.Equal((ushort)130, p1.OutfitId); // Revertido!
        Assert.Equal((ushort)145, p2.OutfitId);

        // Limpa imunidade DR para testar Inversão de Controles no p2
        p2.ControlDiminishingImmunityUntilTick = 0;

        // C) Inversão de Controles + Cadeia de Formas + Crescimento com Teto (HardBonusCap = 0.30, mesmo após 3 usos de +0.20!)
        for (var c = 0; c < 3; c++)
        {
            loop.EnqueueIntent(1, new UseSkillIntentPacket("test_invert_and_chain", GridDirection.West, 2, null));
            for (var t = 0; t < 42; t++)
                loop.StepSingleTick();
        }

        Assert.Equal((byte)3, p1.ActiveFormChain!.StepIndex);
        Assert.Equal(0.30, p1.CappedProgressionBonuses["muscle_repetitions"], 3); // Cravado no teto HardBonusCap=0.30!

        // Reaplica inversão fresca e testa que pedir passo Norte move p2 para o SUL!
        p2.ControlDiminishingImmunityUntilTick = 0;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_invert_and_chain", GridDirection.West, 2, null));
        loop.StepSingleTick();
        var p2PosBeforeMove = loop.Grid.GetEntity(2)!.Position;
        loop.EnqueueIntent(2, new MoveStepIntentPacket(GridDirection.North, 1));
        loop.StepSingleTick();
        Assert.Equal(new TileCoord(p2PosBeforeMove.X, p2PosBeforeMove.Y + 1, 0), loop.Grid.GetEntity(2)!.Position); // Norte invertido para Sul!

        // D) Regra Imposta na Área ("pacifism_no_violence" com AppliesToCaster = true): nem o próprio conjurador causa dano dentro da área!
        for (var t = 0; t < 45; t++)
            loop.StepSingleTick();
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_symmetric_pacifism_law", GridDirection.South, 0, null));
        for (var t = 0; t < 15; t++)
            loop.StepSingleTick();

        var p2HpUnderPacifism = p2.Hp;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("elastico_rajada_cartas", GridDirection.West, 2, null));
        for (var t = 0; t < 10; t++)
            loop.StepSingleTick();
        Assert.True(p2.Hp >= p2HpUnderPacifism); // A regra simétrica impediu 100% do dano até do próprio conjurador!
    }
}
