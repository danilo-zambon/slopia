using ApprovalStudio;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase2SpatialDslAndSimulatorTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void AllRepositorySkills_PassFourStageApprovalGateIncludingHeadlessSimulator()
    {
        var payload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var report = ApprovalPipeline.AuditPayload(payload);

        Assert.Empty(report.SchemaErrors);
        Assert.Empty(report.IpLeaks);
        Assert.True(report.PowerEvaluations.Count >= 9);
        Assert.All(report.PowerEvaluations, e => Assert.True(e.IsApproved, $"{e.SkillId}: {string.Join(", ", e.Violations)}"));
        Assert.All(report.SimulationResults, s => Assert.True(s.Passed, $"{s.SkillId}: {s.FailureReason}"));
        Assert.True(report.IsApproved);
    }

    [Fact]
    public void HeadlessCombatSimulator_RejectsDegenerateInfiniteStunlockSkill()
    {
        var stunlockSkill = new SpatialSkillDefinition(
            Id: "broken_stunlock",
            NameKey: "skill.crimson_wave_slash.name",
            DescriptionKey: "skill.crimson_wave_slash.desc",
            PowerSourceId: "umbral_vessel",
            Grade: PowerGrade.Grade1,
            Targeting: SpatialTargetingMode.TargetLock,
            ExhaustGroupId: "attack",
            TileMaskId: null,
            RangeSqm: 3,
            RequiresLineOfSight: true,
            CooldownMs: 1000,
            CastTimeMs: 0,
            ResourceCost: 5,
            HpPercentCost: 0,
            Conditions: [],
            BindingVow: null,
            Effects:
            [
                new RealtimeEffectOperation(RealtimeEffectOpKind.MovementControl, DurationMs: 2500)
            ],
            Visual: new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#FFFFFF", "#CCCCCC", "#000000", 1));

        var sim = HeadlessCombatSimulator.SimulateSkill(stunlockSkill, new Dictionary<string, TileMaskDefinition>());
        Assert.False(sim.Passed);
        Assert.True(sim.TargetControlLockRatio > HeadlessCombatSimulator.MaxAllowedTargetLockRatio);
    }

    [Fact]
    public void SpatialDsl_ExecutesParryCounter_PullDisplacement_TemporaryWall_Trap_AndSummon()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var dslVisual = new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#88CCFF", "#2244AA", "#FFFFFF", 7701);
        SpatialSkillDefinition[] syntheticDslSkills =
        [
            new(
                "gravity_pull_hook", "skill.santuario_desmantelar.name", "skill.santuario_desmantelar.desc",
                "astral_lexicon", PowerGrade.Grade2, SpatialTargetingMode.TargetLock, "attack", null, 5, true,
                2000, 0, 10, 0, [], null,
                [new RealtimeEffectOperation(RealtimeEffectOpKind.Displacement, DisplacementSqm: -2)],
                dslVisual with { PrimaryColorHex = "#11AAFF", Seed = 7701 }, Scope: SkillScope.Tree),
            new(
                "mirror_parry_stance", "skill.infinito_barreira_assintotica.name", "skill.infinito_barreira_assintotica.desc",
                "astral_lexicon", PowerGrade.Grade2, SpatialTargetingMode.Self, "support", null, 0, false,
                3000, 0, 10, 0, [], null,
                [new RealtimeEffectOperation(RealtimeEffectOpKind.ParryWindow, PotencyMultiplier: 1.5, DurationMs: 1200)],
                dslVisual with { Archetype = ProceduralVfxArchetype.AuraPulse, PrimaryColorHex = "#22CCAA", Seed = 7702 }, Scope: SkillScope.Tree),
            new(
                "astral_prism_wall", "skill.infinito_barreira_assintotica.name", "skill.infinito_barreira_assintotica.desc",
                "astral_lexicon", PowerGrade.Grade2, SpatialTargetingMode.GroundTrap, "support", null, 5, true,
                4000, 0, 10, 0, [], null,
                [new RealtimeEffectOperation(RealtimeEffectOpKind.SpawnTemporaryWall, DurationMs: 4000)],
                dslVisual with { Archetype = ProceduralVfxArchetype.DomainBarrier, PrimaryColorHex = "#3388EE", Seed = 7703 }, Scope: SkillScope.Tree),
            new(
                "vow_snare_sigil", "skill.elastico_goma_adesiva.name", "skill.elastico_goma_adesiva.desc",
                "vow_weaver", PowerGrade.Grade2, SpatialTargetingMode.GroundTrap, "support", null, 5, true,
                4000, 0, 10, 0, [], null,
                [new RealtimeEffectOperation(RealtimeEffectOpKind.SpawnGroundTrap, ScalingStat: StatAttribute.Focus, PotencyMultiplier: 1.5, Element: DamageElement.Astral, DurationMs: 6000)],
                dslVisual with { Archetype = ProceduralVfxArchetype.CrystalShards, PrimaryColorHex = "#CC44DD", Seed = 7704 }, Scope: SkillScope.Tree),
            new(
                "test_sentinel_summon", "skill.infinito_barreira_assintotica.name", "skill.infinito_barreira_assintotica.desc",
                "umbral_vessel", PowerGrade.Grade2, SpatialTargetingMode.Self, "support", null, 0, false,
                4000, 0, 15, 0, [], null,
                [new RealtimeEffectOperation(RealtimeEffectOpKind.SummonEntity, StatAttribute.Focus, 0.8, DamageElement.Umbral, DurationMs: 8000)],
                dslVisual with { Archetype = ProceduralVfxArchetype.ShadowTendrils, PrimaryColorHex = "#55EE88", Seed = 7705 }, Scope: SkillScope.Tree)
        ];
        var content = ContentBundleCompiler.BuildImmutableSnapshot(
            basePayload with { Skills = [.. basePayload.Skills, .. syntheticDslSkills] },
            "phase2_dsl_test", 1);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 123);

        var hero = new LiveActorState
        {
            EntityId = 1,
            CharacterId = "c1",
            Name = "Hero",
            Hp = 250,
            MaxHp = 250,
            PrimaryResource = 250,
            MaxPrimaryResource = 250,
            BaseAttackPower = 40
        };
        var rival = new LiveActorState
        {
            EntityId = 2,
            CharacterId = "c2",
            Name = "Rival",
            Hp = 300,
            MaxHp = 300,
            PrimaryResource = 200,
            MaxPrimaryResource = 200,
            BaseAttackPower = 35
        };

        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(rival, new TileCoord(13, 10, 0)));

        // 1. Puxão espacial (gravity_pull_hook puxa Rival de X=13 para X=11!)
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("gravity_pull_hook", GridDirection.East, rival.EntityId, null));
        _ = loop.StepSingleTick();
        Assert.Equal(new TileCoord(11, 10, 0), loop.Grid.GetEntity(rival.EntityId)!.Position);

        // Avança exaustão
        for (var i = 0; i < 35; i++) _ = loop.StepSingleTick();

        // 2. Hero abre janela de Parry (mirror_parry_stance) e Rival ataca -> Rival sofre contra-golpe e Hero ganha janela de Riposte!
        var rivalHpBeforeParry = rival.Hp;
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("mirror_parry_stance", GridDirection.East, 0, null));
        _ = loop.StepSingleTick();

        loop.EnqueueIntent(rival.EntityId, new SetTargetIntentPacket(hero.EntityId));
        _ = loop.StepSingleTick();
        Assert.True(rival.Hp < rivalHpBeforeParry);
        Assert.True(hero.ParryRiposteReadyUntilTick > loop.CurrentTick);
        loop.EnqueueIntent(rival.EntityId, new SetTargetIntentPacket(0));

        for (var i = 0; i < 35; i++) _ = loop.StepSingleTick();

        // 3. Parede Temporária em (12, 10, 0) corta LoS e restaura terreno após 4s (80 ticks)
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("astral_prism_wall", GridDirection.East, 0, new TileCoord(12, 10, 0)));
        _ = loop.StepSingleTick();
        Assert.Equal(TerrainTileKind.MagicWall, loop.Grid.GetTerrain(new TileCoord(12, 10, 0)));
        Assert.False(loop.Grid.HasLineOfSight(new TileCoord(10, 10, 0), new TileCoord(14, 10, 0)));

        for (var i = 0; i < 85; i++) _ = loop.StepSingleTick();
        Assert.Equal(TerrainTileKind.Grass, loop.Grid.GetTerrain(new TileCoord(12, 10, 0)));

        // 4. Armadilha de piso em (12, 10, 0) detona e enraíza Rival ao pisar
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("vow_snare_sigil", GridDirection.East, 0, new TileCoord(12, 10, 0)));
        _ = loop.StepSingleTick();
        Assert.Single(loop.GroundTraps);

        var hpBeforeTrap = rival.Hp;
        loop.EnqueueIntent(rival.EntityId, new MoveStepIntentPacket(GridDirection.East, 1));
        _ = loop.StepSingleTick();
        Assert.Empty(loop.GroundTraps);
        Assert.True(rival.Hp < hpBeforeTrap);
        Assert.True(rival.MovementLockedUntilTick > loop.CurrentTick);

        for (var i = 0; i < 35; i++) _ = loop.StepSingleTick();

        // 5. Invocação física (test_sentinel_summon) surge no grid ocupando sqm real
        var entitiesBefore = loop.Grid.EntityCount;
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("test_sentinel_summon", GridDirection.South, 0, null));
        _ = loop.StepSingleTick();
        Assert.Equal(entitiesBefore + 1, loop.Grid.EntityCount);
    }

    [Fact]
    public void SpatialDomain_EnforcesPerimeterBarrier_SureHitThroughWalls_AndDomainClashRules()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var domainSkill = new SpatialSkillDefinition(
            Id: "sovereign_abyss_horizon",
            NameKey: "skill.infinito_dominio_vazio.name",
            DescriptionKey: "skill.infinito_dominio_vazio.desc",
            PowerSourceId: "astral_lexicon",
            Grade: PowerGrade.SpecialGrade,
            Targeting: SpatialTargetingMode.SpatialDomain,
            ExhaustGroupId: "domain",
            TileMaskId: null,
            RangeSqm: 5,
            RequiresLineOfSight: false,
            CooldownMs: 30000,
            CastTimeMs: 0,
            ResourceCost: 40,
            HpPercentCost: 0,
            Conditions: [],
            BindingVow: new BindingVowConstraintSpec("test_vow_no_heal", "vow.voto_sacrificio_total.desc", 0.5, ForbidsSelfHeal: true),
            Effects:
            [
                new RealtimeEffectOperation(RealtimeEffectOpKind.ExpandSpatialDomain, StatAttribute.Focus, 1.4, DamageElement.Astral, DurationMs: 8000, TickIntervalMs: 500, RadiusSqm: 5, SureHitInsideDomain: true)
            ],
            Visual: new SkillVisualSpec(ProceduralVfxArchetype.GravityVortex, "#6366F1", "#1E1B4B", "#E0E7FF", 7702),
            Scope: SkillScope.Tree);
        var content = ContentBundleCompiler.BuildImmutableSnapshot(
            basePayload with { Skills = [.. basePayload.Skills, domainSkill] },
            "phase2_domain_test", 1);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 99);

        var casterA = new LiveActorState
        {
            EntityId = 10,
            CharacterId = "ca",
            Name = "CasterA",
            Level = 20,
            Hp = 800, // <= 45% de 2000 e sobrevive ao impacto inicial da disputa de domínio!
            MaxHp = 2000,
            PrimaryResource = 200,
            MaxPrimaryResource = 200
        };
        var targetB = new LiveActorState
        {
            EntityId = 20,
            CharacterId = "cb",
            Name = "TargetB",
            Level = 20,
            Hp = 900,
            MaxHp = 2000,
            PrimaryResource = 200,
            MaxPrimaryResource = 200
        };

        Assert.True(loop.TrySpawnActor(casterA, new TileCoord(0, 0, 0)));
        Assert.True(loop.TrySpawnActor(targetB, new TileCoord(4, 0, 0)));

        // Coloca parede sólida entre CasterA (0,0) e TargetB (4,0)
        loop.Grid.SetTerrain(new TileCoord(2, 0, 0), TerrainTileKind.StoneWall);
        Assert.False(loop.Grid.HasLineOfSight(new TileCoord(0, 0, 0), new TileCoord(4, 0, 0)));

        // CasterA expande Domínio de raio 5 sqm
        loop.EnqueueIntent(casterA.EntityId, new UseSkillIntentPacket("sovereign_abyss_horizon", GridDirection.East, 0, null));
        _ = loop.StepSingleTick();

        Assert.Single(loop.ActiveDomains);
        Assert.True(casterA.ForbidSelfHealFromVow);

        // 1. Sure-Hit dentro do Domínio permite acertar TargetB através da parede interna!
        var hpBeforeSureHit = targetB.Hp;
        for (var i = 0; i < 45; i++) _ = loop.StepSingleTick();
        Assert.True(targetB.Hp < hpBeforeSureHit);

        // 2. Barreira do perímetro (raio 5): TargetB caminha até X=5 (borda interna) mas é bloqueado ao tentar cruzar para X=6!
        Assert.True(loop.Grid.TryTeleportEntity(targetB.EntityId, new TileCoord(5, 0, 0)));
        loop.EnqueueIntent(targetB.EntityId, new MoveStepIntentPacket(GridDirection.East, 1));
        _ = loop.StepSingleTick();
        Assert.Equal(new TileCoord(5, 0, 0), loop.Grid.GetEntity(targetB.EntityId)!.Position);

        // 3. Domain Clash equilibrado: TargetB (mesmo nível/grau) também expande Domínio sobreposto -> ambos ficam IsClashing = true!
        targetB.Hp = 800;
        loop.EnqueueIntent(targetB.EntityId, new UseSkillIntentPacket("sovereign_abyss_horizon", GridDirection.West, 0, null));
        _ = loop.StepSingleTick();

        Assert.Equal(2, loop.ActiveDomains.Count);
        Assert.All(loop.ActiveDomains, d => Assert.True(d.IsClashing));

        // 4. Teste direto de domínio massivamente superior (>= 1.35x) estilhaçando o rival
        var domains = new List<ActiveSpatialDomain>(loop.ActiveDomains);
        var apexDomain = new ActiveSpatialDomain
        {
            DomainId = 999,
            OwnerEntityId = 30,
            OwnerIsMonster = false,
            SkillId = "apex",
            Center = new TileCoord(2, 0, 0),
            RadiusSqm = 5,
            RefinementScore = domains[0].RefinementScore * 1.80,
            PulseDamage = 90,
            Element = DamageElement.Astral,
            SureHit = true,
            PulseIntervalTicks = 20,
            Visual = loop.ActiveDomains[0].Visual
        };

        var outcome = SpatialDomainRules.ResolveOverlap(apexDomain, domains);
        Assert.Equal(DomainClashOutcome.NewDomainShatteredExisting, outcome);
        Assert.Single(domains);
        Assert.Equal(999UL, domains[0].DomainId);
    }
}
