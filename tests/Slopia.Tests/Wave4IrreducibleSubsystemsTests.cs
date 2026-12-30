using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Xunit;

namespace Slopia.Tests;

public sealed class Wave4IrreducibleSubsystemsTests
{
    private static string LocateRepoDataDir() => Slopia.Server.Program.ResolveDataDirectory();

    [Fact]
    public void Wave4Subsystems_ExecuteTimeStopImpulseQueueAndRewind_PortalProjectileRelay_AuthoritativeStealthAndDetection_AndReactiveDestructibleTerrain()
    {
        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(LocateRepoDataDir());

        // S01.A: Parada de Tempo com enfileiramento de golpes e projéteis congelados!
        var timeStopSkill = new SpatialSkillDefinition(
            "test_localized_timestop",
            "skill.stasis_chronicle_horizon.name",
            "skill.stasis_chronicle_horizon.desc",
            "astral_lexicon",
            PowerGrade.SpecialGrade,
            SpatialTargetingMode.Self,
            "domain",
            null,
            6,
            false,
            2000,
            0,
            15,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.DomainBarrier, "#FFD60A", "#001D3D", "#FFFFFF", 90401, 8, 1.35f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.S01_TemporalClockAndRewind,
                    Temporal: new TemporalManipSpec(
                        TemporalOperationMode.TimeStopBubble,
                        DurationOrLookbackMs: 1000, // 20 ticks
                        RadiusSqm: 6,
                        FreezeProjectilesAndQueueImpulses: true,
                        TemporalResistanceAllowMs: 500))
            ]);

        // S01.B: Retorno de Estado (RewindSnapshot 2s atrás + reconstrução de parede)
        var rewindSkill = new SpatialSkillDefinition(
            "test_causal_rewind",
            "skill.hex_aegis_ward.name",
            "skill.hex_aegis_ward.desc",
            "vow_weaver",
            PowerGrade.Grade1,
            SpatialTargetingMode.TargetLock,
            "healing",
            null,
            6,
            false,
            2000,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#FF9F1C", "#2EC4B6", "#FFFFFF", 90402, 6, 1.15f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.S01_TemporalClockAndRewind,
                    Temporal: new TemporalManipSpec(
                        TemporalOperationMode.RewindSnapshot,
                        DurationOrLookbackMs: 1500,
                        RestoreBrokenConstructs: true))
            ]);

        // S02: Par de Portais Bidirecionais que transporta pessoas E projéteis lineares!
        var portalSkill = new SpatialSkillDefinition(
            "test_bidirectional_portal",
            "skill.beacon_cube_sanctuary.name",
            "skill.beacon_cube_sanctuary.desc",
            "astral_lexicon",
            PowerGrade.Grade2,
            SpatialTargetingMode.CrosshairTileMask,
            "movement",
            "single_center",
            8,
            false,
            1500,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.GravityVortex, "#7209B7", "#03045E", "#4CC9F0", 90403, 7, 1.12f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.S02_TopologicalLinkAndPocket,
                    Topological: new TopologicalPocketSpec(
                        TopologicalLinkMode.BidirectionalPortalPair,
                        MaxDistanceSqm: 6,
                        DurationMs: 10000,
                        RelayProjectilesPreservingVector: true))
            ]);

        // S03: Invisibilidade verdadeira no filtro AOI + Sensor de Detecção que revela furtivos!
        var trueStealthSkill = new SpatialSkillDefinition(
            "test_true_aoi_stealth",
            "skill.phantom_decoy_ambush.name",
            "skill.phantom_decoy_ambush.desc",
            "umbral_vessel",
            PowerGrade.Grade2,
            SpatialTargetingMode.Self,
            "support",
            null,
            0,
            false,
            1500,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.ShadowTendrils, "#212529", "#000000", "#ADB5BD", 90404, 5, 1.0f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.S03_PerObserverPerceptualFilter,
                    Perceptual: new PerceptualFilterSpec(PerceptualFilterMode.TrueStealth, DurationMs: 8000))
            ]);

        var intentCompassSkill = new SpatialSkillDefinition(
            "test_intent_compass",
            "skill.mirror_parry_stance.name",
            "skill.mirror_parry_stance.desc",
            "breath_cadence",
            PowerGrade.Grade1,
            SpatialTargetingMode.Self,
            "special",
            null,
            6,
            false,
            1500,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.CrystalShards, "#3A86FF", "#023E8A", "#FFFFFF", 90405, 6, 1.22f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.S03_PerObserverPerceptualFilter,
                    Perceptual: new PerceptualFilterSpec(
                        PerceptualFilterMode.DetectIntentEnergyOrSound,
                        DurationMs: 8000,
                        RadiusSqm: 7,
                        ScalesWithAttackerHostileIntent: true))
            ]);

        // S04: Destruição/Reconstrução Regenerativa de parede + Terreno Persistente de Água Condutiva reagindo com Gelo!
        var carveAndWaterTerrainSkill = new SpatialSkillDefinition(
            "test_carve_and_water_surface",
            "skill.bipolar_frostfire_wall.name",
            "skill.bipolar_frostfire_wall.desc",
            "null_grimoire",
            PowerGrade.Grade1,
            SpatialTargetingMode.CrosshairTileMask,
            "support",
            "single_center",
            6,
            false,
            1000,
            0,
            10,
            0.0,
            [],
            null,
            [],
            new SkillVisualSpec(ProceduralVfxArchetype.ExpandingWave, "#00B4D8", "#0077B6", "#CAF0F8", 90406, 6, 1.15f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.S04_ReactiveAndDestructibleTerrain,
                    ReactiveTerrain: new ReactiveTerrainSpec(
                        PersistentSurfaceKind.ConductiveWater,
                        DurationMs: 8000,
                        CarveOrReconstructWalls: true,
                        AutoRegenerateMapAfterMs: 2000))
            ]);

        var cryoFreezeReactionSkill = new SpatialSkillDefinition(
            "test_cryo_reaction_pulse",
            "skill.bipolar_frostfire_wall.name",
            "skill.bipolar_frostfire_wall.desc",
            "astral_lexicon",
            PowerGrade.Grade2,
            SpatialTargetingMode.CrosshairTileMask,
            "attack",
            "single_center",
            6,
            false,
            1000,
            0,
            10,
            0.0,
            [],
            null,
            [new RealtimeEffectOperation(RealtimeEffectOpKind.DirectDamage, PotencyMultiplier: 1.0, Element: DamageElement.Cryo)],
            new SkillVisualSpec(ProceduralVfxArchetype.CrystalShards, "#90E0EF", "#03045E", "#FFFFFF", 90407, 5, 1.12f),
            ComposablePieces:
            [
                new ComposableSkillPiece(
                    ComposablePieceKind.S04_ReactiveAndDestructibleTerrain,
                    ReactiveTerrain: new ReactiveTerrainSpec(PersistentSurfaceKind.GlacialIceSheet, DurationMs: 6000))
            ]);

        var singleCenterMask = new TileMaskDefinition("single_center", ["X"]);
        var extPayload = basePayload with
        {
            TileMasks = [.. basePayload.TileMasks, singleCenterMask],
            Skills = [.. basePayload.Skills, timeStopSkill, rewindSkill, portalSkill, trueStealthSkill, intentCompassSkill, carveAndWaterTerrainSkill, cryoFreezeReactionSkill]
        };
        var content = ContentBundleCompiler.BuildImmutableSnapshot(extPayload, "wave4hash", 1);
        var store = new HotReloadContentStore(content);
        var loop = new AuthoritativeWorldLoop(store, rngSeed: 40404);
        loop.PvpFeatureFlagOverride = true;

        var chrono = new LiveActorState
        {
            EntityId = 1,
            CharacterId = "c1",
            Name = "Chrono",
            Hp = 500,
            MaxHp = 500,
            PrimaryResource = 400,
            MaxPrimaryResource = 400,
            BaseAttackPower = 40
        };
        var target = new LiveActorState
        {
            EntityId = 2,
            CharacterId = "t2",
            Name = "Observer",
            Hp = 600,
            MaxHp = 600,
            PrimaryResource = 400,
            MaxPrimaryResource = 400,
            BaseAttackPower = 35
        };

        var initialOutbox = new List<OutboundEnvelope>();
        Assert.True(loop.TrySpawnActor(chrono, new TileCoord(10, 10, 0), 4, initialOutbox));
        Assert.True(loop.TrySpawnActor(target, new TileCoord(12, 10, 0), 4, initialOutbox));

        // 1) S01 Parada de Tempo: alvo congelado não consegue se mover e o dano recebido fica enfileirado (HP inalterado durante a parada),
        // explodindo atomicamente no tick exato em que o tempo volta!
        loop.StepSingleTick(); // Grava snapshot inicial em (12,10,0) com HP=600
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_localized_timestop", GridDirection.East, 0, null));
        loop.StepSingleTick();

        // Tenta mover o alvo congelado -> bloqueado!
        loop.EnqueueIntent(2, new MoveStepIntentPacket(GridDirection.East, 1));
        chrono.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("elastico_rajada_cartas", GridDirection.East, 2, null));
        loop.StepSingleTick();

        Assert.Equal(new TileCoord(12, 10, 0), loop.Grid.GetEntity(2)!.Position); // Congelado!
        Assert.Equal(600, target.Hp); // Golpe ainda congelado na borda temporal!

        // Avança até a retomada do tempo (20 ticks) -> o impulso enfileirado detona de uma só vez!
        for (var t = 0; t < 22; t++)
            loop.StepSingleTick();
        Assert.True(target.Hp < 600);

        // S01.B Retorno de Estado: restaura HP perdido de 1.5s atrás!
        chrono.GlobalCooldownUntilTick = 0;
        chrono.ExhaustUntilTick.Clear();
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_causal_rewind", GridDirection.East, 2, null));
        loop.StepSingleTick();
        Assert.Equal(600, target.Hp); // Revertido ao snapshot anterior!

        // 2) S03 Furtividade Autoritativa no AOI + Detecção por Intenção:
        chrono.GlobalCooldownUntilTick = 0;
        chrono.ExhaustUntilTick.Clear();
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_true_aoi_stealth", GridDirection.South, 0, null));
        var stealthOutbox = loop.StepSingleTick();
        Assert.DoesNotContain(1UL, target.KnownAoiEntities); // Removido da visão de rede do oponente!
        Assert.Contains(stealthOutbox, e => e.TargetEntityId == 2 && e.Packet is EntityDespawnPacket dp && dp.EntityId == 1);

        // Oponente ativa Bússola de Detecção -> o servidor volta a transmitir o furtivo imediatamente!
        loop.EnqueueIntent(2, new UseSkillIntentPacket("test_intent_compass", GridDirection.West, 0, null));
        var revealOutbox = loop.StepSingleTick();
        Assert.Contains(1UL, target.KnownAoiEntities);
        Assert.Contains(revealOutbox, e => e.TargetEntityId == 2 && e.Packet is EntitySpawnPacket sp && sp.EntityId == 1);

        // 3) S02 Portais Bidirecionais retransmitindo Projétil Linear!
        // Colocamos um monstro longe em (20, 10, 0) (fora do RangeSqm=5 normal de pure_arc_lance/umbral_lance_bolt sem alvo!)
        var farDummy = new LiveActorState
        {
            EntityId = 3,
            CharacterId = "d3",
            Name = "FarDummy",
            IsMonster = true,
            HomeSpawn = new TileCoord(20, 10, 0),
            Hp = 200,
            MaxHp = 200
        };
        Assert.True(loop.TrySpawnActor(farDummy, new TileCoord(20, 10, 0)));

        // Portal liga TileA=(11,10,0) <-> TileB=(18,10,0)
        chrono.GlobalCooldownUntilTick = 0;
        chrono.ExhaustUntilTick.Clear();
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_bidirectional_portal", GridDirection.East, 0, new TileCoord(18, 10, 0)));
        loop.StepSingleTick();

        // Dispara umbral_lance_bolt sem TargetEntityId para Leste: entra em (11,10), sai em (18,10) e acerta farDummy em (20,10)!
        chrono.GlobalCooldownUntilTick = 0;
        chrono.ExhaustUntilTick.Clear();
        chrono.SkillCooldownUntilTick.Clear();
        chrono.LockedTargetEntityId = 0;
        loop.EnqueueIntent(1, new UseSkillIntentPacket("elastico_rajada_cartas", GridDirection.East, 0, null));
        loop.StepSingleTick();
        Assert.True(farDummy.Hp < 200); // Projétil atravessou o portal e atingiu o alvo a 10 sqm!

        // 4) S04 Destruição Regenerativa de Parede + Reação Elemental Água + Gelo = Explosão Criogênica & Piso Glacial!
        var wallTile = new TileCoord(12, 10, 0); // Onde target está? Não, colocamos parede em (14, 10, 0)
        var destructibleWall = new TileCoord(14, 10, 0);
        loop.Grid.SetTerrain(destructibleWall, TerrainTileKind.StoneWall);

        chrono.GlobalCooldownUntilTick = 0;
        chrono.ExhaustUntilTick.Clear();
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_carve_and_water_surface", GridDirection.East, 0, destructibleWall));
        loop.StepSingleTick();
        Assert.Equal(TerrainTileKind.DungeonFloor, loop.Grid.GetTerrain(destructibleWall)); // Parede desmontada!
        Assert.Equal(PersistentSurfaceKind.ConductiveWater, loop.ReactiveSurfaces[destructibleWall].Surface);

        // Lança Gelo sobre a Água Condutiva -> Reage virando GlacialIceSheet!
        chrono.GlobalCooldownUntilTick = 0;
        chrono.ExhaustUntilTick.Clear();
        loop.EnqueueIntent(1, new UseSkillIntentPacket("test_cryo_reaction_pulse", GridDirection.East, 0, destructibleWall));
        loop.StepSingleTick();
        Assert.Equal(PersistentSurfaceKind.GlacialIceSheet, loop.ReactiveSurfaces[destructibleWall].Surface);

        // Após 2000ms (42 ticks), o mapa regenera automaticamente a parede original StoneWall!
        for (var t = 0; t < 45; t++)
            loop.StepSingleTick();
        Assert.Equal(TerrainTileKind.StoneWall, loop.Grid.GetTerrain(destructibleWall));
    }
}
