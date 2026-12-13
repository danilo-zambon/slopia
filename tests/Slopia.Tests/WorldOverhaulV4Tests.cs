using Slopia.Core.Classes;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class WorldOverhaulV4Tests
{
    private static (string TempDir, WorldDatabase Db, ClassCatalog Classes) CreateTestEnv()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-v4-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "v4.db");
        return (tempDir, new WorldDatabase(dbPath), ClassCatalog.LoadDefault());
    }

    private static void CleanupDir(string dir)
    {
        if (Directory.Exists(dir))
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore sqlite cleanup */ }
        }
    }

    [Fact]
    public void DeathScreen_PveDefeatTriggersPlayerDiedMessageBlocksMoveAndRespawnsAtChosenCity()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 42);
            var (player, init) = sim.ConnectPlayer("HeroidesMorto", "mago");
            var snap = init.Select(m => m.Message).OfType<WorldSnapshotMessage>().First();

            player.Record.Xp = 200;
            player.Record.Gold = 400;
            player.Record.Hp = 1;
            // Descobre tambem a Bastilha do Sol para poder escolher reviver la!
            player.Record.DiscoveredWaystoneIds.Add("ws_bastilha_sol");
            db.SavePlayer(player.Record);

            var strongMob = snap.Monsters.First(m => m.IsAggressive && m.Level >= 40);
            player.Record.X = strongMob.X;
            player.Record.Y = strongMob.Y;
            player.Record.Z = strongMob.Z;

            PlayerDiedMessage? diedMsg = null;
            for (var t = 0; t < 300 && diedMsg is null; t++)
            {
                var tickOut = sim.StepTick();
                diedMsg ??= tickOut.Where(m => m.PlayerId == player.Record.Id).Select(m => m.Message).OfType<PlayerDiedMessage>().FirstOrDefault();
            }

            Assert.NotNull(diedMsg);
            Assert.NotNull(player.PendingDeath);
            Assert.False(diedMsg.Death.IsPvpDeath);
            Assert.True(diedMsg.Death.XpLost > 0);
            Assert.True(diedMsg.Death.GoldLost > 0);
            Assert.Contains(diedMsg.Death.RespawnOptions, w => w.Id == "ws_vila_slopia");
            Assert.Contains(diedMsg.Death.RespawnOptions, w => w.Id == "ws_bastilha_sol");

            // Enquanto na Tela de Morte, nao pode andar!
            var deadX = player.Record.X;
            var deadY = player.Record.Y;
            sim.StepTick();
            sim.StepTick();
            sim.EnqueueCommand(player.Record.Id, new MoveIntent(1, 0));
            sim.StepTick();
            Assert.Equal(deadX, player.Record.X);
            Assert.Equal(deadY, player.Record.Y);

            // Escolhe reviver na Bastilha do Sol!
            sim.EnqueueCommand(player.Record.Id, new RespawnIntent("ws_bastilha_sol"));
            sim.StepTick();

            Assert.Null(player.PendingDeath);
            Assert.True(player.Record.Hp > 0);
            var bastilhaWs = sim.Map.Structures.GetWaystoneById("ws_bastilha_sol")!;
            Assert.True(Math.Abs(player.Record.X - bastilhaWs.X) <= 2 && Math.Abs(player.Record.Y - bastilhaWs.Y) <= 2);
            Assert.Equal(0, player.Record.Z);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void ElevationLevels_TibiaStyleMultiFloorTraversalWorksUpAndDownWithAoiIsolation()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 15);
            var (hero, _) = sim.ConnectPlayer("Escalador", "guerreiro");
            var (surfaceWatcher, _) = sim.ConnectPlayer("SentinelaSup", "arqueiro");

            var vila = sim.Map.Cities[0];
            // 1. Torre NW da Vila de Slopia sobe Z=0 -> Z=+1 -> Z=+2!
            var towerStairX = vila.MinX + 1;
            var towerStairY = vila.MinY + 1;
            Assert.Equal(TileType.StairsUp, sim.Map.GetTile(towerStairX, towerStairY, 0));

            hero.Record.X = towerStairX + 1;
            hero.Record.Y = towerStairY;
            hero.Record.Z = 0;
            sim.StepTick();
            sim.StepTick();

            // Caminha sobre a escada '<' -> sobe automaticamente para Z = +1!
            sim.EnqueueCommand(hero.Record.Id, new MoveIntent(-1, 0));
            sim.StepTick();
            Assert.Equal(1, hero.Record.Z);

            // Isolamento AOI por elevação Z: observador em Z=0 NÃO vê jogador no andar Z=+1!
            WorldSnapshotMessage? watcherSnap = null;
            for (var t = 0; t < 4 && watcherSnap is null; t++)
                watcherSnap = sim.StepTick().Where(m => m.PlayerId == surfaceWatcher.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().FirstOrDefault();
            Assert.NotNull(watcherSnap);
            Assert.DoesNotContain(watcherSnap.Players, p => p.Id == hero.Record.Id);

            // Sobe a segunda escada da torre para Z = +2!
            Assert.Equal(TileType.StairsUp, sim.Map.GetTile(towerStairX + 1, towerStairY, 1));
            hero.Record.X = towerStairX + 1;
            hero.Record.Y = towerStairY + 1;
            sim.StepTick();
            sim.StepTick();
            sim.EnqueueCommand(hero.Record.Id, new MoveIntent(0, -1));
            sim.StepTick();
            Assert.Equal(2, hero.Record.Z);

            // 2. Desce nos Esgotos da Vila de Slopia (Z=0 -> Z=-1)!
            var sewerX = vila.Spawn.X + 3;
            var sewerY = vila.MaxY - 3;
            Assert.Equal(TileType.StairsDown, sim.Map.GetTile(sewerX, sewerY, 0));
            hero.Record.X = sewerX - 1;
            hero.Record.Y = sewerY;
            hero.Record.Z = 0;
            sim.StepTick();
            sim.StepTick();
            sim.EnqueueCommand(hero.Record.Id, new MoveIntent(1, 0));
            sim.StepTick();
            Assert.Equal(-1, hero.Record.Z);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void PhysicalDungeonsAndRaids_AreEmbeddedInWorldMapWithWaystonesAndMultiFloorBosses()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 77);

            // Todas as 10 Masmorras e todas as 4 Raides são estruturas físicas no mapa!
            var physicalDungeons = sim.Map.Structures.Structures.Where(s => s.Kind == StructureKind.Dungeon).ToList();
            var physicalRaids = sim.Map.Structures.Structures.Where(s => s.Kind == StructureKind.Raid).ToList();
            Assert.Equal(10, physicalDungeons.Count);
            Assert.Equal(4, physicalRaids.Count);

            // Cada Masmorra e Raide tem sua própria Waystone física na entrada e escada '>' descendo ao subsolo!
            foreach (var d in physicalDungeons)
            {
                Assert.NotNull(d.WaystoneId);
                var ws = sim.Map.Structures.GetWaystoneById(d.WaystoneId!);
                Assert.NotNull(ws);
                Assert.Equal(TileType.Waystone, sim.Map.GetTile(ws.X, ws.Y, ws.Z));
                Assert.Equal(TileType.StairsDown, sim.Map.GetTile(d.CenterX, d.CenterY - 1, 0));
            }

            foreach (var r in physicalRaids)
            {
                Assert.NotNull(r.WaystoneId);
                var ws = sim.Map.Structures.GetWaystoneById(r.WaystoneId!);
                Assert.NotNull(ws);
                Assert.Equal(TileType.Waystone, sim.Map.GetTile(ws.X, ws.Y, ws.Z));
                Assert.Equal(TileType.StairsDown, sim.Map.GetTile(r.CenterX, r.CenterY - 2, 0));
            }

            // Verifica que o Chefe da primeira Masmorra existe fisicamente no mapa aberto em Z=-2 (sem instância!)
            var firstDungeon = physicalDungeons[0];
            var (explorer, _) = sim.ConnectPlayer("DesbravadorDng", "paladino");
            explorer.Record.X = firstDungeon.CenterX;
            explorer.Record.Y = firstDungeon.CenterY - 8;
            explorer.Record.Z = -2;

            WorldSnapshotMessage? dngSnap = null;
            for (var t = 0; t < 4 && dngSnap is null; t++)
                dngSnap = sim.StepTick().Where(m => m.PlayerId == explorer.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().FirstOrDefault();

            Assert.NotNull(dngSnap);
            Assert.Equal(-2, dngSnap.CurrentZ);
            Assert.Null(dngSnap.CurrentInstance);
            Assert.Contains(dngSnap.Monsters, m => m.Z == -2 && m.Name == EndgameCatalog.DungeonTiers[0].BossName);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void Waystones_DiscoverOnExplorationPersistAndTeleportWithMinecraftStyleRules()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 22);
            var (player, _) = sim.ConnectPlayer("ViajanteWS", "cronomante");
            player.Record.Gold = 200;

            // Começa apenas com Vila de Slopia descoberta; tentar teleportar para Bastilha do Sol ainda bloqueado!
            sim.EnqueueCommand(player.Record.Id, new TeleportWaystoneIntent("ws_bastilha_sol"));
            var blockedOut = sim.StepTick();
            Assert.Contains(blockedOut, m => m.PlayerId == player.Record.Id && m.Message is ErrorMessage);

            // Caminha perto da Waystone da Bastilha do Sol -> descobre automaticamente!
            var bastilhaWs = sim.Map.Structures.GetWaystoneById("ws_bastilha_sol")!;
            player.Record.X = bastilhaWs.X;
            player.Record.Y = bastilhaWs.Y + 2;
            player.Record.Z = 0;
            sim.StepTick();
            sim.StepTick();
            sim.EnqueueCommand(player.Record.Id, new MoveIntent(0, -1));
            sim.StepTick();

            Assert.Contains("ws_bastilha_sol", player.Record.DiscoveredWaystoneIds);

            // Estando próximo à Waystone da Bastilha, teleportar de volta à Vila de Slopia é GRÁTIS (0g)!
            var goldBeforeFree = player.Record.Gold;
            sim.EnqueueCommand(player.Record.Id, new TeleportWaystoneIntent("ws_vila_slopia"));
            sim.StepTick();
            Assert.Equal(goldBeforeFree, player.Record.Gold);
            var vilaWs = sim.Map.Structures.GetWaystoneById("ws_vila_slopia")!;
            Assert.True(Math.Abs(player.Record.X - vilaWs.X) <= 2 && Math.Abs(player.Record.Y - vilaWs.Y) <= 2);

            // Longe de qualquer Waystone, teleporte remoto custa 25g e leva à Bastilha do Sol!
            var farPos = sim.Map.FindRandomWalkableNear(vilaWs.X + 35, vilaWs.Y, 0, 8, new Random(5));
            Assert.NotNull(farPos);
            player.Record.X = farPos.Value.X;
            player.Record.Y = farPos.Value.Y;
            sim.EnqueueCommand(player.Record.Id, new TeleportWaystoneIntent("ws_bastilha_sol"));
            sim.StepTick();
            Assert.Equal(goldBeforeFree - 25, player.Record.Gold);
            Assert.True(Math.Abs(player.Record.X - bastilhaWs.X) <= 2 && Math.Abs(player.Record.Y - bastilhaWs.Y) <= 2);

            // Persistência SQLite WAL confirmada!
            var reloaded = db.LoadOrCreatePlayer("ViajanteWS", sim.Map.TownSpawn, classes, "cronomante", new Random(1));
            Assert.Contains("ws_bastilha_sol", reloaded.DiscoveredWaystoneIds);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void EnemyVillages_ExpandOverTimeAndStampPalisadesAndWatchtower()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            // Intervalo curto para testar expansão orgânica de aldeias inimigas!
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 11, enemyVillageExpansionIntervalTicks: 20);
            var firstVillage = sim.Map.Structures.EnemyVillages[0];
            Assert.Equal(1, sim.GetEnemyVillagesSummary().First(v => v.Id == firstVillage.Id).Stage);

            // Avança ticks -> aldeia expande para estágio 3+, construindo paliçadas e torre de vigia (Z=+1) e invocando o Chefe!
            for (var t = 0; t < 75; t++)
                sim.StepTick();

            var summary = sim.GetEnemyVillagesSummary().First(v => v.Id == firstVillage.Id);
            Assert.True(summary.Stage >= 3, $"Aldeia inimiga deveria ter expandido para estágio >= 3, atual: {summary.Stage}");
            Assert.True(summary.ChieftainAlive, "Aldeia expandida (Estágio 3+) deve possuir Chefe da Aldeia!");
            Assert.Equal(TileType.Palisade, sim.Map.GetTile(firstVillage.CenterX - 7, firstVillage.CenterY - 3, 0));
            Assert.Equal(TileType.StairsUp, sim.Map.GetTile(firstVillage.CenterX - 5, firstVillage.CenterY - 5, 0));
            Assert.Equal(TileType.StairsDown, sim.Map.GetTile(firstVillage.CenterX - 5, firstVillage.CenterY - 5, 1));
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void WorldMap_HasRealisticHydrologyMountainRangesElaborateCitiesRuinsAndAnimeLandmarks()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 99);
            var map = sim.Map;

            // 1. Cidades elaboradas com Fonte, Fogueira de Forja, Portas, Casas, Waystone e Escadas multi-andar!
            var vila = map.Cities[0];
            var cityTiles = new HashSet<TileType>();
            for (var y = vila.MinY; y <= vila.MaxY; y++)
                for (var x = vila.MinX; x <= vila.MaxX; x++)
                    cityTiles.Add(map.GetTile(x, y, 0));

            Assert.Contains(TileType.Fountain, cityTiles);
            Assert.Contains(TileType.Waystone, cityTiles);
            Assert.Contains(TileType.HouseFloor, cityTiles);
            Assert.Contains(TileType.Door, cityTiles);
            Assert.Contains(TileType.Campfire, cityTiles);
            Assert.Contains(TileType.StairsUp, cityTiles);
            Assert.Contains(TileType.StairsDown, cityTiles);

            // 2. Ruínas de cidades + 12 Homenagens de Animes/Jogos + Estruturas de ambientação
            Assert.True(map.Structures.Structures.Count(s => s.Kind == StructureKind.CityRuins) >= 4);
            Assert.True(map.Structures.Structures.Count(s => s.Kind is StructureKind.AnimeGameLandmark or StructureKind.Lighthouse) >= 12);
            Assert.Contains(map.Structures.Structures, s => s.Id == "lm_mako_reactor");
            Assert.Contains(map.Structures.Structures, s => s.Id == "lm_bonfire_shrine");
            Assert.Contains(map.Structures.Structures, s => s.Id == "lm_double_dungeon");
            Assert.Contains(map.Structures.Structures, s => s.Id == "lm_kami_lookout");

            // 3. Descansar no Santuário da Fogueira de Cinzas (homenagem Dark Souls) restaura 100% HP/MP!
            var bonfire = map.Structures.Structures.First(s => s.Id == "lm_bonfire_shrine");
            var (hero, _) = sim.ConnectPlayer("CavaleiroCinzas", "cacador_cinzas");
            hero.Record.X = bonfire.CenterX + 1;
            hero.Record.Y = bonfire.CenterY;
            hero.Record.Hp = 10;
            hero.Record.Mp = 2;
            sim.EnqueueCommand(hero.Record.Id, new InteractIntent());
            var restOut = sim.StepTick();
            Assert.Equal(hero.Derived.MaxHp, hero.Record.Hp);
            Assert.Equal(hero.Derived.MaxMp, hero.Record.Mp);
            Assert.Contains(restOut, m => m.Message is LogMessage l && l.Text.Contains("Dark Souls", StringComparison.OrdinalIgnoreCase));

            // 4. Geografia realista: mares (DeepWater), rios/lagos (Water), praias (Sand), cadeias montanhosas (Mountain/Cliff) e platôs Z=+1!
            var seenTiles = new HashSet<TileType>();
            var sawUpperMountainPlateau = false;
            for (var x = -500; x <= 500; x += 9)
            {
                for (var y = -500; y <= 500; y += 9)
                {
                    seenTiles.Add(map.GetTile(x, y, 0));
                    if (!sawUpperMountainPlateau && map.GetTile(x, y, 1) is TileType.CaveFloor or TileType.Snow or TileType.Cliff)
                        sawUpperMountainPlateau = true;
                }
            }

            Assert.Contains(TileType.DeepWater, seenTiles);
            Assert.Contains(TileType.Water, seenTiles);
            Assert.Contains(TileType.Sand, seenTiles);
            Assert.Contains(TileType.Mountain, seenTiles);
            Assert.Contains(TileType.Cliff, seenTiles);
            Assert.True(sawUpperMountainPlateau, "Cadeias montanhosas devem gerar platôs elevados no andar Z=+1!");
        }
        finally
        {
            CleanupDir(dir);
        }
    }
}
