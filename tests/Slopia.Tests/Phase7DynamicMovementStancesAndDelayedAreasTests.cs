using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class Phase7DynamicMovementStancesAndDelayedAreasTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void LegacyTurnConversion_Uses2SecondsBaseline_AndAllowsPerSkillAdjustment()
    {
        Assert.Equal(2000, SimClock.ConvertLegacyTurnsToMs(1.0));
        Assert.Equal(6000, SimClock.ConvertLegacyTurnsToMs(3.0));
        Assert.Equal(3000, SimClock.ConvertLegacyTurnsToMs(2.0, skillScaleFactor: 0.75));
    }

    [Fact]
    public void DynamicMovementSpeed_DependsOnAttributes_TerrainFriction_SpeedEffects_AndDiagonalIsDoubled()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 707);

        // Prepara faixa de Estrada (0.75), Grama (1.00) e Areia (1.35)
        loop.Grid.SetTerrain(new TileCoord(11, 10, 0), TerrainTileKind.Road);
        loop.Grid.SetTerrain(new TileCoord(12, 10, 0), TerrainTileKind.Grass);
        loop.Grid.SetTerrain(new TileCoord(13, 10, 0), TerrainTileKind.Sand);
        loop.Grid.SetTerrain(new TileCoord(14, 11, 0), TerrainTileKind.Sand);

        var slowRunner = new LiveActorState { EntityId = 1, CharacterId = "r1", Name = "Novice", Level = 1, Agility = 0 };
        var fastRunner = new LiveActorState { EntityId = 2, CharacterId = "r2", Name = "Sprinter", Level = 20, Agility = 25 };

        Assert.True(loop.TrySpawnActor(slowRunner, new TileCoord(10, 10, 0), baseStepTicks: 8));
        Assert.True(loop.TrySpawnActor(fastRunner, new TileCoord(10, 20, 0), baseStepTicks: 8));
        loop.Grid.SetTerrain(new TileCoord(11, 20, 0), TerrainTileKind.Grass);

        // 1. Atributos: Sprinter (Agility=25, Nv.20) na Grama tem menos ticks de passo do que Novice (Agility=0, Nv.1) na Grama!
        loop.EnqueueIntent(slowRunner.EntityId, new MoveStepIntentPacket(GridDirection.East, 1)); // pisa em Road (11,10)
        loop.EnqueueIntent(fastRunner.EntityId, new MoveStepIntentPacket(GridDirection.East, 1)); // pisa em Grass (11,20)
        var step1Out = loop.StepSingleTick();

        var roadStep = step1Out.Select(e => e.Packet).OfType<EntityStepPacket>().First(p => p.EntityId == slowRunner.EntityId);
        var fastGrassStep = step1Out.Select(e => e.Packet).OfType<EntityStepPacket>().First(p => p.EntityId == fastRunner.EntityId);

        Assert.Equal((ushort)6, roadStep.StepDurationTicks); // 8 * 0.75 (Road) = 6 ticks
        Assert.True(fastGrassStep.StepDurationTicks < 8); // 8 / (1 + 25*0.015 + 19*0.008) = ~5 ticks < 8 ticks base na Grama!

        // Avança até liberar próximo passo de slowRunner
        for (var i = 0; i < 8; i++) _ = loop.StepSingleTick();

        // 2. Terreno: Grass (1.00) = 8 ticks vs Sand (1.35) = 11 ticks vs Diagonal em Sand = 22 ticks (2x)!
        loop.EnqueueIntent(slowRunner.EntityId, new MoveStepIntentPacket(GridDirection.East, 2)); // pisa em Grass (12,10)
        var grassStep = loop.StepSingleTick().Select(e => e.Packet).OfType<EntityStepPacket>().First(p => p.EntityId == slowRunner.EntityId);
        Assert.Equal((ushort)8, grassStep.StepDurationTicks);

        for (var i = 0; i < 10; i++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(slowRunner.EntityId, new MoveStepIntentPacket(GridDirection.East, 3)); // pisa em Sand (13,10)
        var sandStep = loop.StepSingleTick().Select(e => e.Packet).OfType<EntityStepPacket>().First(p => p.EntityId == slowRunner.EntityId);
        Assert.True(sandStep.StepDurationTicks > grassStep.StepDurationTicks);
        Assert.True(grassStep.StepDurationTicks > roadStep.StepDurationTicks);

        for (var i = 0; i < 14; i++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(slowRunner.EntityId, new MoveStepIntentPacket(GridDirection.SouthEast, 4)); // diagonal em Sand (14,11)
        var sandDiagStep = loop.StepSingleTick().Select(e => e.Packet).OfType<EntityStepPacket>().First(p => p.EntityId == slowRunner.EntityId);
        Assert.Equal((ushort)(sandStep.StepDurationTicks * SimClock.DiagonalStepMultiplier), sandDiagStep.StepDurationTicks);

        // 3. Efeitos de Haste/Slow (relampago_velocidade_divina concede Haste >= 1.6x!)
        slowRunner.PrimaryResource = 150;
        for (var i = 0; i < 25; i++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(slowRunner.EntityId, new UseSkillIntentPacket("relampago_velocidade_divina", GridDirection.East, 0, null));
        _ = loop.StepSingleTick();
        Assert.True(slowRunner.ActiveSpeedEffectMultiplier > 1.2);
    }

    [Fact]
    public void FightStances_AndChaseMode_ModifyDamageMitigation_AndAutoPursueLockedTarget()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());

        static int MeasureSingleHit(ImmutableWorldContent c, FightStance attackerStance, FightStance defenderStance)
        {
            var sim = new AuthoritativeWorldLoop(new HotReloadContentStore(c), rngSeed: 12345);
            var atk = new LiveActorState
            {
                EntityId = 1,
                CharacterId = "a",
                Name = "Atk",
                BaseAttackPower = 50,
                AutoAttackIntervalTicks = 6,
                Stance = attackerStance
            };
            var def = new LiveActorState
            {
                EntityId = 2,
                CharacterId = "d",
                Name = "Def",
                Hp = 500,
                MaxHp = 500,
                BaseDefense = 12,
                Stance = defenderStance
            };
            sim.TrySpawnActor(atk, new TileCoord(10, 10, 0));
            sim.TrySpawnActor(def, new TileCoord(11, 10, 0));
            sim.EnqueueIntent(atk.EntityId, new SetTargetIntentPacket(def.EntityId));
            _ = sim.StepSingleTick();
            return 500 - def.Hp;
        }

        var dmgOffVsOff = MeasureSingleHit(content, FightStance.Offensive, FightStance.Offensive);
        var dmgBalVsBal = MeasureSingleHit(content, FightStance.Balanced, FightStance.Balanced);
        var dmgDefVsDef = MeasureSingleHit(content, FightStance.Defensive, FightStance.Defensive);

        Assert.True(dmgOffVsOff > dmgBalVsBal);
        Assert.True(dmgBalVsBal > dmgDefVsDef);

        // Modo de Perseguição (Chase): personagem caminha automaticamente de X=10 até X=14 para alcançar e atacar alvo em X=15!
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 99);
        var hero = new LiveActorState { EntityId = 10, CharacterId = "h", Name = "Chaser", AutoAttackRangeSqm = 1, AutoAttackIntervalTicks = 6 };
        var dummyPos = new TileCoord(15, 10, 0);
        var dummy = new LiveActorState { EntityId = 20, CharacterId = "m", Name = "Dummy", IsMonster = true, HomeSpawn = dummyPos, Hp = 300, MaxHp = 300, AggroRadiusSqm = 0 };

        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(dummy, dummyPos));

        // Em Stand (padrão), travar alvo distante não move o jogador
        loop.EnqueueIntent(hero.EntityId, new SetTargetIntentPacket(dummy.EntityId));
        for (var i = 0; i < 10; i++) _ = loop.StepSingleTick();
        Assert.Equal(new TileCoord(10, 10, 0), loop.Grid.GetEntity(hero.EntityId)!.Position);

        // Ativa ChaseMode.Chase via protocolo -> servidor aproxima o jogador automaticamente e inicia auto-attacks!
        loop.EnqueueIntent(hero.EntityId, new SetCombatModesIntentPacket(FightStance.Offensive, ChaseMode.Chase));
        for (var i = 0; i < 30; i++) _ = loop.StepSingleTick();

        Assert.Equal(1, loop.Grid.GetEntity(hero.EntityId)!.Position.ChebyshevDistance2D(new TileCoord(15, 10, 0)));
        Assert.True(dummy.Hp < 300);
    }

    [Fact]
    public void Cooldowns_EnforceShortGlobalCooldown_GroupExhaustionIncludingSpecial_AndIndividualCooldown()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 77);

        var hero = new LiveActorState
        {
            EntityId = 1,
            CharacterId = "h",
            Name = "Caster",
            Hp = 600,
            MaxHp = 600,
            PrimaryResource = 500,
            MaxPrimaryResource = 500
        };
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));

        // Avança 20 ticks para satisfazer eventuais cargas estacionárias
        for (var i = 0; i < 20; i++) _ = loop.StepSingleTick();

        // 1. Dispara skill do grupo 'attack' (santuario_desmantelar) e no MESMO tick tenta skill do grupo 'support' (infinito_barreira_assintotica)
        // -> Bloqueada pelo Intervalo Global Curto (GCD = 250ms / 5 ticks)!
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("santuario_desmantelar", GridDirection.East, 0, null));
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("infinito_barreira_assintotica", GridDirection.East, 0, null));
        _ = loop.StepSingleTick();

        Assert.True(hero.SkillCooldownUntilTick.ContainsKey("santuario_desmantelar"));
        Assert.False(hero.SkillCooldownUntilTick.ContainsKey("infinito_barreira_assintotica")); // GCD impediu o burst instantâneo!

        // 2. Após 6 ticks (> 250ms GCD, mas ainda dentro dos 1500ms de exaustão de 'attack'):
        // - Outra skill de 'attack' continua bloqueada pela exaustão de grupo;
        // - Mas 'infinito_barreira_assintotica' ('support') já está liberada do GCD!
        for (var i = 0; i < 6; i++) _ = loop.StepSingleTick();

        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("divergente_impacto_duplo", GridDirection.East, 0, null)); // grupo attack -> bloqueada!
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("infinito_barreira_assintotica", GridDirection.East, 0, null)); // grupo support -> permitida!
        _ = loop.StepSingleTick();

        Assert.False(hero.SkillCooldownUntilTick.ContainsKey("divergente_impacto_duplo"));
        Assert.True(hero.ActiveSustainedToggles.ContainsKey("infinito_barreira_assintotica"));

        // Avança 20 ticks e aciona grupo 'special' (infinito_reversao_vermelho)
        for (var i = 0; i < 20; i++) _ = loop.StepSingleTick();
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("infinito_reversao_vermelho", GridDirection.East, 0, null));
        for (var i = 0; i < 15; i++) _ = loop.StepSingleTick();

        Assert.True(hero.ExhaustUntilTick.ContainsKey("special"));
    }

    [Fact]
    public void AreaPatterns_CoverLineConeRadiusHollowRingCrossFreeform_AndDelayedSkillAllowsPositionalEscape()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var origin = new TileCoord(20, 20, 0);

        // 1. Verifica projeção das 6 famílias geométricas declarativas em data/combat/tile_masks.json
        var line = TileMaskGeometry.ProjectMask(content.TileMasks["beam_north_5"], origin, GridDirection.North);
        var cone = TileMaskGeometry.ProjectMask(content.TileMasks["wide_cone_5x4"], origin, GridDirection.North);
        var radius = TileMaskGeometry.ProjectMask(content.TileMasks["radius_disc_5x5"], origin, GridDirection.North);
        var ring = TileMaskGeometry.ProjectMask(content.TileMasks["hollow_ring_5x5"], origin, GridDirection.North);
        var cross = TileMaskGeometry.ProjectMask(content.TileMasks["orthogonal_cross_5x5"], origin, GridDirection.North);
        var freeform = TileMaskGeometry.ProjectMask(content.TileMasks["freeform_sigil_5x5"], origin, GridDirection.North);

        Assert.Equal(5, line.Count);
        Assert.Equal(9, cone.Count); // 1 + 3 + 5
        Assert.Equal(21, radius.Count); // disco 5x5 sem os 4 cantos extremos
        Assert.Equal(16, ring.Count); // borda 5x5 oca: nem o centro (20,20) nem o anel interno 3x3 são atingidos!
        Assert.DoesNotContain(origin, ring);
        Assert.DoesNotContain(new TileCoord(20, 19, 0), ring);
        Assert.Contains(new TileCoord(20, 18, 0), ring);
        Assert.Equal(9, cross.Count);
        Assert.Equal(8, freeform.Count);

        // 2. Efeito Atrasado Esquivável (abyssal_orb_barrage sintética com impactDelayMs = 650ms / 13 ticks e radius_disc_5x5):
        // Dois alvos estão dentro da área no instante da conjuração; Dodger sai da área antes do tick 13 e escapa 100%!
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());
        var delayedSkill = new SpatialSkillDefinition(
            Id: "abyssal_orb_barrage",
            NameKey: "skill.infinito_lapso_azul.name",
            DescriptionKey: "skill.infinito_lapso_azul.desc",
            PowerSourceId: "umbral_vessel",
            Grade: PowerGrade.Grade1,
            Targeting: SpatialTargetingMode.CrosshairTileMask,
            ExhaustGroupId: "special",
            TileMaskId: "radius_disc_5x5",
            RangeSqm: 6,
            RequiresLineOfSight: true,
            CooldownMs: 6000,
            CastTimeMs: 0,
            ResourceCost: 20,
            HpPercentCost: 0,
            Conditions: [],
            BindingVow: null,
            Effects: [new RealtimeEffectOperation(RealtimeEffectOpKind.DirectDamage, StatAttribute.Focus, 2.2, DamageElement.Umbral)],
            Visual: new SkillVisualSpec(ProceduralVfxArchetype.GravityVortex, "#7C3AED", "#312E81", "#DDD6FE", 7709),
            ImpactDelayMs: 650,
            Scope: SkillScope.Tree);
        var delayedContent = ContentBundleCompiler.BuildImmutableSnapshot(
            basePayload with { Skills = [.. basePayload.Skills, delayedSkill] },
            "phase7_delayed_test", 1);
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(delayedContent), rngSeed: 808);
        var caster = new LiveActorState { EntityId = 1, CharacterId = "c", Name = "Mage", PrimaryResource = 200, MaxPrimaryResource = 200, BaseAttackPower = 50 };
        var dodger = new LiveActorState { EntityId = 2, CharacterId = "d", Name = "Dodger", Hp = 300, MaxHp = 300 };
        var stationaryVictim = new LiveActorState { EntityId = 3, CharacterId = "v", Name = "Stationary", Hp = 300, MaxHp = 300 };

        Assert.True(loop.TrySpawnActor(caster, new TileCoord(10, 10, 0)));
        Assert.True(loop.TrySpawnActor(dodger, new TileCoord(15, 10, 0))); // Na borda Leste do disco centrado em (13,10)
        Assert.True(loop.TrySpawnActor(stationaryVictim, new TileCoord(13, 10, 0))); // No centro do impacto (13,10)

        // Satisfaz carga estacionária de 700ms (14 ticks) do conjurador
        for (var i = 0; i < 16; i++) _ = loop.StepSingleTick();

        loop.EnqueueIntent(caster.EntityId, new UseSkillIntentPacket("abyssal_orb_barrage", GridDirection.East, 0, new TileCoord(13, 10, 0)));
        _ = loop.StepSingleTick();

        // No tick da conjuração, o efeito está pendente e NENHUM alvo sofreu dano ainda!
        Assert.Single(loop.DelayedSkillImpacts);
        Assert.Equal(300, dodger.Hp);
        Assert.Equal(300, stationaryVictim.Hp);

        // Dodger dá 1 passo para Leste (16, 10, 0 -> fora do raio 2 de (13,10,0)) antes do impacto!
        loop.EnqueueIntent(dodger.EntityId, new MoveStepIntentPacket(GridDirection.East, 1));
        for (var i = 0; i < 15; i++) _ = loop.StepSingleTick();

        Assert.Empty(loop.DelayedSkillImpacts);
        Assert.Equal(300, dodger.Hp); // Escapou 100% ao sair do tile antes do impacto!
        Assert.True(stationaryVictim.Hp < 300); // Quem permaneceu no tile sofreu o impacto!
    }

    [Fact]
    public void ChasePathfinding_NavigatesAroundWalls_UShapedTraps_AvoidsStairs_AndFindsLineOfSightForRanged()
    {
        var content = ContentBundleCompiler.LoadFromDirectory(LocateRepoDataDir());
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 909);

        // 1. Armadilha em formato de "U" (exige recuar para Oeste primeiro e contornar as paredes para alcançar o inimigo a Leste!)
        for (var y = -3; y <= 3; y++)
            loop.Grid.SetTerrain(new TileCoord(3, y, 0), TerrainTileKind.StoneWall);
        for (var x = -1; x <= 3; x++)
        {
            loop.Grid.SetTerrain(new TileCoord(x, -3, 0), TerrainTileKind.StoneWall);
            loop.Grid.SetTerrain(new TileCoord(x, 3, 0), TerrainTileKind.StoneWall);
        }
        // Coloca escada no caminho alternativo Norte para validar que a perseguição NUNCA pisa acidentalmente em escadas!
        loop.Grid.SetTerrain(new TileCoord(3, -4, 0), TerrainTileKind.StairsDown);

        var chaser = new LiveActorState
        {
            EntityId = 50,
            CharacterId = "astar_hero",
            Name = "AStarHero",
            BaseAttackPower = 30,
            AutoAttackRangeSqm = 1,
            AutoAttackIntervalTicks = 6,
            Chase = ChaseMode.Chase
        };
        var enemy = new LiveActorState
        {
            EntityId = 51,
            CharacterId = "astar_mob",
            Name = "WallMob",
            IsMonster = true,
            IsTrainingDummy = true,
            Hp = 500_000,
            MaxHp = 500_000,
            BaseDefense = 0
        };

        Assert.True(loop.TrySpawnActor(chaser, new TileCoord(1, 0, 0), baseStepTicks: 2));
        Assert.True(loop.TrySpawnActor(enemy, new TileCoord(5, 0, 0), baseStepTicks: 4));
        loop.EnqueueIntent(chaser.EntityId, new SetTargetIntentPacket(enemy.EntityId));

        for (var i = 0; i < 80; i++)
            _ = loop.StepSingleTick();

        var finalPos = loop.Grid.GetEntity(chaser.EntityId)!.Position;
        Assert.Equal(0, finalPos.Z); // Nunca pisou na escada!
        Assert.True(finalPos.ChebyshevDistance2D(new TileCoord(5, 0, 0)) <= 1,
            $"A* deveria sair da armadilha em U, contornar as paredes e chegar ao inimigo (pos final={finalPos}).");
        Assert.True(enemy.Hp < 500_000, "Apos contornar a parede em U, o jogador deve atacar o inimigo.");

        // 2. Atacante à distância (alcance 4) atrás de parede bloqueando LoS: mesmo dentro do alcance 4,
        // deve contornar a parede até obter Linha de Visão limpa!
        var ranger = new LiveActorState
        {
            EntityId = 52,
            CharacterId = "astar_ranger",
            Name = "Ranger",
            BaseAttackPower = 25,
            AutoAttackRangeSqm = 4,
            AutoAttackIntervalTicks = 6,
            Chase = ChaseMode.Chase
        };
        var dummyRanged = new LiveActorState
        {
            EntityId = 53,
            CharacterId = "astar_ranged_mob",
            Name = "RangedMob",
            IsMonster = true,
            IsTrainingDummy = true,
            Hp = 500_000,
            MaxHp = 500_000,
            BaseDefense = 0
        };
        loop.Grid.SetTerrain(new TileCoord(12, 0, 0), TerrainTileKind.StoneWall);
        loop.Grid.SetTerrain(new TileCoord(12, 1, 0), TerrainTileKind.StoneWall);
        loop.Grid.SetTerrain(new TileCoord(12, -1, 0), TerrainTileKind.StoneWall);

        Assert.True(loop.TrySpawnActor(ranger, new TileCoord(10, 0, 0), baseStepTicks: 2));
        Assert.True(loop.TrySpawnActor(dummyRanged, new TileCoord(14, 0, 0), baseStepTicks: 4));
        loop.EnqueueIntent(ranger.EntityId, new SetTargetIntentPacket(dummyRanged.EntityId));

        for (var i = 0; i < 40; i++)
            _ = loop.StepSingleTick();

        var rangerPos = loop.Grid.GetEntity(ranger.EntityId)!.Position;
        Assert.True(loop.Grid.HasLineOfSight(rangerPos, new TileCoord(14, 0, 0)),
            $"Atacante a distancia deve contornar parede para obter LoS (pos={rangerPos}).");
        Assert.True(dummyRanged.Hp < 500_000);
    }
}
