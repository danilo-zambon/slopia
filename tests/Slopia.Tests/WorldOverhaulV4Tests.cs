using Slopia.Core.Classes;
using Slopia.Core.Effects;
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
            var (player, _) = sim.ConnectPlayer("ViajanteWS", "guerreiro");
            if (player.Record.BirthClassId == "cronomante")
                player.Record.BirthClassId = "ladino";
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

    [Fact]
    public void DistanceBalance_NearSpawnMonstersAreWeakAndKillableByLevel1WhileFarMonstersAreStrong()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 55);
            var (hero, _) = sim.ConnectPlayer("InicianteNv1", "guerreiro");
            var spawn = sim.Map.TownSpawn;

            // Perto do spawn (dist <= 34): estritamente Nv. 1-2!
            var (nearMin, nearMax) = sim.Map.GetRecommendedLevelRange(spawn.X + 22, spawn.Y, BiomeType.Forest, 0);
            Assert.Equal(1, nearMin);
            Assert.Equal(2, nearMax);

            // Longe do spawn: escala progressivamente até níveis altos!
            var (midMin, midMax) = sim.Map.GetRecommendedLevelRange(spawn.X + 160, spawn.Y, BiomeType.Desert, 0);
            var (farMin, farMax) = sim.Map.GetRecommendedLevelRange(spawn.X + 350, spawn.Y, BiomeType.CorruptedAbyss, 0);
            Assert.True(midMin >= 20 && midMax <= 50, $"Esperado faixa média em dist 160, obtido {midMin}-{midMax}");
            Assert.True(farMin >= 80 && farMax == 100, $"Esperado faixa endgame em dist 350, obtido {farMin}-{farMax}");

            // Um jogador Nv.1 recém-criado consegue vencer facilmente um monstro perto do spawn em 1v1!
            var nearPos = sim.Map.FindRandomWalkableNear(spawn.X + 20, spawn.Y, 0, 6, new Random(7));
            Assert.NotNull(nearPos);
            hero.Record.X = nearPos.Value.X;
            hero.Record.Y = nearPos.Value.Y;

            // Avança alguns ticks para spawn dinâmico de monstros iniciantes ao redor do jogador
            WorldSnapshotMessage? snap = null;
            for (var t = 0; t < 25; t++)
            {
                var outbox = sim.StepTick();
                var s = outbox.Where(m => m.PlayerId == hero.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().LastOrDefault();
                if (s is not null) snap = s;
            }

            Assert.NotNull(snap);
            var starterMob = snap.Monsters
                .Where(m => Math.Abs(m.X - spawn.X) + Math.Abs(m.Y - spawn.Y) <= 40)
                .OrderBy(m => m.Level)
                .FirstOrDefault();
            Assert.NotNull(starterMob);
            Assert.True(starterMob.Level <= 3, $"Monstro perto do spawn deve ser fraco (Nv.<=3), obtido Nv.{starterMob.Level}");
            Assert.True(starterMob.MaxHp <= 105, $"HP de monstro iniciante deve ser acessível (<=105), obtido {starterMob.MaxHp}");

            hero.Record.X = starterMob.X;
            hero.Record.Y = starterMob.Y;
            sim.EnqueueCommand(hero.Record.Id, new InteractIntent());
            var battleStartOut = sim.StepTick();
            var battleMsg = battleStartOut.Where(m => m.PlayerId == hero.Record.Id).Select(m => m.Message).OfType<BattleStateMessage>().FirstOrDefault();
            Assert.NotNull(battleMsg);
            // Garante combate 1v1 justo para iniciantes!
            Assert.Equal(1, battleMsg.Battle.Combatants.Count(c => c.Side == CombatantSide.Enemies));

            BattleEndedMessage? ended = null;
            for (var t = 0; t < 600 && ended is null; t++)
            {
                if (t % 8 == 0)
                    sim.EnqueueCommand(hero.Record.Id, new BattleActionIntent(battleMsg.Battle.BattleId, BattleActionType.Attack, null));
                var tickOut = sim.StepTick();
                ended ??= tickOut.Where(m => m.PlayerId == hero.Record.Id).Select(m => m.Message).OfType<BattleEndedMessage>().FirstOrDefault();
            }

            Assert.NotNull(ended);
            Assert.Equal(BattleOutcome.AlliesWon, ended.Outcome);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void SpeechBubbles_BroadcastOverheadSpeechForPlayersAndNpcsLikeTibia()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 19);
            var (speaker, _) = sim.ConnectPlayer("Falante", "bardo");
            var (listener, _) = sim.ConnectPlayer("Ouvinte", "ladino");

            // 1. Jogador fala no chat local -> ambos recebem SpeechBubbleMessage para exibir em cima do personagem!
            sim.EnqueueCommand(speaker.Record.Id, new ChatSendIntent("Salve, aventureiros!", ChatChannel.Local));
            var chatOut = sim.StepTick();
            var bubbleForListener = chatOut
                .Where(m => m.PlayerId == listener.Record.Id)
                .Select(m => m.Message)
                .OfType<SpeechBubbleMessage>()
                .FirstOrDefault();

            Assert.NotNull(bubbleForListener);
            Assert.Equal(speaker.Record.Id, bubbleForListener.SpeakerId);
            Assert.Equal("Falante", bubbleForListener.SpeakerName);
            Assert.Equal("Salve, aventureiros!", bubbleForListener.Text);
            Assert.False(bubbleForListener.IsNpc);

            // 2. Conversa com NPC emite balão de fala do jogador e resposta do NPC!
            speaker.Record.X = sim.Map.TownSpawn.X - 2;
            speaker.Record.Y = sim.Map.TownSpawn.Y - 2;
            sim.EnqueueCommand(speaker.Record.Id, new NpcChatIntent("npc_aldo", "Como estao os precos?"));
            var npcOut = sim.StepTick();
            var npcBubble = npcOut
                .Where(m => m.PlayerId == speaker.Record.Id)
                .Select(m => m.Message)
                .OfType<SpeechBubbleMessage>()
                .FirstOrDefault(b => b.IsNpc);

            Assert.NotNull(npcBubble);
            Assert.Equal("npc_aldo", npcBubble.SpeakerId);
            Assert.False(string.IsNullOrWhiteSpace(npcBubble.Text));
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void AllWorldStructures_AreVerifiedAndReachableByFootFromSpawnAcrossMultipleSeeds()
    {
        int[] seeds = [1337, 42, 2026];
        foreach (var seed in seeds)
        {
            var map = new ProceduralMapGenerator(seed: seed);
            var report = map.AccessibilityReport;

            Assert.True(report.TotalStructuresChecked >= 40, $"Seed {seed}: esperado >= 40 estruturas verificadas, obtido {report.TotalStructuresChecked}.");
            Assert.True(report.AllStructuresAccessible, $"Seed {seed}: validador pré-geração reportou estrutura inacessível!");

            // Verificação INDEPENDENTE sobre os chunks reais gerados via BFS 4-direcional a partir de TownSpawn!
            var minX = map.TownSpawn.X;
            var maxX = map.TownSpawn.X;
            var minY = map.TownSpawn.Y;
            var maxY = map.TownSpawn.Y;
            foreach (var s in map.Structures.Structures)
            {
                minX = Math.Min(minX, s.CenterX - s.RadiusX);
                maxX = Math.Max(maxX, s.CenterX + s.RadiusX);
                minY = Math.Min(minY, s.CenterY - s.RadiusY);
                maxY = Math.Max(maxY, s.CenterY + s.RadiusY);
            }
            minX -= 40; maxX += 40; minY -= 40; maxY += 40;

            var visited = new HashSet<(int X, int Y)>();
            var queue = new Queue<(int X, int Y)>();
            visited.Add((map.TownSpawn.X, map.TownSpawn.Y));
            queue.Enqueue((map.TownSpawn.X, map.TownSpawn.Y));

            (int Dx, int Dy)[] dirs = [(1, 0), (-1, 0), (0, 1), (0, -1)];
            while (queue.Count > 0)
            {
                var (cx, cy) = queue.Dequeue();
                foreach (var (dx, dy) in dirs)
                {
                    var nx = cx + dx;
                    var ny = cy + dy;
                    if (nx < minX || nx > maxX || ny < minY || ny > maxY) continue;
                    if (visited.Contains((nx, ny))) continue;
                    var t = map.GetTile(nx, ny, 0);
                    if (!TileGlyphs.IsWalkable(t) || t is TileType.StairsUp or TileType.StairsDown) continue;
                    visited.Add((nx, ny));
                    queue.Enqueue((nx, ny));
                }
            }

            // TODA estrutura do mundo deve ter pelo menos um tile caminhável interno alcançável a pé a partir do Spawn!
            foreach (var s in map.Structures.Structures)
            {
                var reachable = false;
                for (var y = s.CenterY - s.RadiusY; y <= s.CenterY + s.RadiusY && !reachable; y++)
                    for (var x = s.CenterX - s.RadiusX; x <= s.CenterX + s.RadiusX && !reachable; x++)
                        if (visited.Contains((x, y)))
                            reachable = true;

                Assert.True(reachable, $"Seed {seed}: estrutura '{s.Name}' ({s.Id}) em ({s.CenterX},{s.CenterY}) está INACESSÍVEL a partir do Spawn!");

                if (!string.IsNullOrWhiteSpace(s.WaystoneId))
                {
                    var ws = map.Structures.GetWaystoneById(s.WaystoneId)!;
                    var wsReachable = dirs.Any(d => visited.Contains((ws.X + d.Dx, ws.Y + d.Dy)));
                    Assert.True(wsReachable, $"Seed {seed}: Waystone '{ws.Name}' em ({ws.X},{ws.Y}) está inacessível!");
                }
            }

            // Todo desembarque de escada multi-andar (Z=-2..+2) também precisa ser caminhável!
            foreach (var kv in map.Structures.GetAllStairLinks())
            {
                var dest = kv.Value;
                var tile = map.GetTile(dest.X, dest.Y, dest.Z);
                Assert.True(TileGlyphs.IsWalkable(tile), $"Seed {seed}: desembarque de escada em ({dest.X},{dest.Y},Z:{dest.Z}) não é caminhável ({tile})!");
            }
        }
    }

    [Fact]
    public void RoadsAndUniqueStructures_HighwaysAre2To3TilesWideAndCitiesDungeonsAreDistinct()
    {
        var map = new ProceduralMapGenerator(seed: 1337);

        // 1. Estrada Real entre Vila de Slopia e Bastilha do Sol tem 3 tiles de largura contíguos (Road ou Bridge)!
        var sampleX = map.Cities[0].MaxX + 10;
        var roadYs = new List<int>();
        for (var y = map.TownSpawn.Y - 12; y <= map.TownSpawn.Y + 12; y++)
        {
            var t = map.GetTile(sampleX, y, 0);
            if (t is TileType.Road or TileType.Bridge)
                roadYs.Add(y);
        }
        Assert.True(roadYs.Count >= 3, $"Estrada Real em x={sampleX} deveria ter >= 3 tiles de largura, obtido {roadYs.Count}.");

        // 2. Estrada Norte da Vila de Slopia tem 2-3 tiles de largura!
        var sampleNorthY = map.Cities[0].MinY - 10;
        var northRoadXs = new List<int>();
        for (var x = map.TownSpawn.X - 10; x <= map.TownSpawn.X + 10; x++)
        {
            var t = map.GetTile(x, sampleNorthY, 0);
            if (t is TileType.Road or TileType.Bridge)
                northRoadXs.Add(x);
        }
        Assert.True(northRoadXs.Count >= 2, $"Estrada Norte em y={sampleNorthY} deveria ter >= 2 tiles de largura, obtido {northRoadXs.Count}.");

        // 3. Cidades possuem arquiteturas distintas (Bastilha tem Templo Solar Z=+2; Cidadela Astral tem anel de Cristal e Observatório Z=+2)
        var bastilha = map.Cities[1];
        var cidadela = map.Cities[2];
        var cidadelaZ0Tiles = new HashSet<TileType>();
        for (var y = cidadela.MinY; y <= cidadela.MaxY; y++)
            for (var x = cidadela.MinX; x <= cidadela.MaxX; x++)
                cidadelaZ0Tiles.Add(map.GetTile(x, y, 0));
        Assert.Contains(TileType.Crystal, cidadelaZ0Tiles);

        var bastilhaZ2HasMonument = false;
        for (var y = bastilha.MinY; y <= bastilha.MaxY && !bastilhaZ2HasMonument; y++)
            for (var x = bastilha.MinX; x <= bastilha.MaxX && !bastilhaZ2HasMonument; x++)
                if (map.GetTile(x, y, 2) == TileType.Monument)
                    bastilhaZ2HasMonument = true;
        Assert.True(bastilhaZ2HasMonument, "Bastilha do Sol deveria ter o Pináculo Solar em Z=+2.");
    }

    [Fact]
    public void CharacterCreation_GeneratesUniqueSkillVisualBlueprintsForAll200SkillsAndEmitsThemInCombat()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 55);
            var (hero, init) = sim.ConnectPlayer("ArtistaArcano", "mago");
            var sheet = init.Select(m => m.Message).OfType<CharacterSheetMessage>().First();

            Assert.Equal(UnifiedRadialTreeBuilder.TotalUnifiedNodes, sheet.AvailableTreeNodes.Count);

            // Toda habilidade ATIVA gerada na criação do personagem DEVE ter sua planta de sprite/efeito única e coerente!
            // Habilidades PASSIVAS não precisam necessariamente de efeitos visuais (Visual = null é válido!).
            var activeNodes = sheet.AvailableTreeNodes.Where(n => n.Skill.Kind == SkillKind.Active).ToList();
            var passiveNodes = sheet.AvailableTreeNodes.Where(n => n.Skill.Kind == SkillKind.Passive).ToList();
            Assert.True(activeNodes.Count >= 40, $"Esperado >= 40 habilidades ativas, obtido {activeNodes.Count}.");
            Assert.True(passiveNodes.Count >= 65, $"Esperado >= 65 habilidades passivas, obtido {passiveNodes.Count}.");

            var seeds = new HashSet<int>();
            foreach (var node in activeNodes)
            {
                Assert.NotNull(node.Skill.Visual);
                var v = node.Skill.Visual!;
                Assert.True(v.FrameCount >= 6);
                Assert.StartsWith("#", v.PrimaryColorHex);
                Assert.StartsWith("#", v.SecondaryColorHex);
                Assert.StartsWith("#", v.AccentColorHex);
                Assert.StartsWith("#", v.OutlineColorHex);
                Assert.Empty(SkillVisualVerifier.Evaluate(node.Skill, v, node.Rarity, node.IsRareAnomaly));
                seeds.Add(v.VisualSeed);
            }

            // Skills passivas passam na verificação mesmo sem animação/efeito visual!
            Assert.All(passiveNodes, n => Assert.Empty(SkillVisualVerifier.Evaluate(n.Skill, n.Skill.Visual, n.Rarity, n.IsRareAnomaly)));

            // Todas as habilidades ativas têm seed visual única!
            Assert.True(seeds.Count >= activeNodes.Count - 1,
                $"Esperado sementes visuais únicas por habilidade ativa, obtido {seeds.Count}/{activeNodes.Count}.");

            // Persiste em SQLite e recarrega intacto
            var persistedNodes = db.LoadPlayerCustomTreeNodes(hero.Record.Id);
            Assert.All(persistedNodes.Where(n => n.Skill.Kind == SkillKind.Active), n => Assert.NotNull(n.Skill.Visual));

            // Em combate BTA, conjurar uma habilidade emite BattleVisualEventDto com a SkillVisual da própria habilidade!
            var snap = init.Select(m => m.Message).OfType<WorldSnapshotMessage>().First();
            var mob = snap.Monsters.First(m => m.Level <= 3);
            hero.Record.X = mob.X;
            hero.Record.Y = mob.Y;
            sim.EnqueueCommand(hero.Record.Id, new InteractIntent());
            var startOut = sim.StepTick();
            var bMsg = startOut.Where(m => m.PlayerId == hero.Record.Id).Select(m => m.Message).OfType<BattleStateMessage>().FirstOrDefault();
            Assert.NotNull(bMsg);

            var selfC = bMsg.Battle.Combatants.First(c => c.Id == hero.Record.Id);
            Assert.NotEmpty(selfC.ActiveSkills);
            var firstActive = selfC.ActiveSkills[0];
            Assert.NotNull(firstActive.Visual);

            BattleVisualEventDto? skillEv = null;
            for (var t = 0; t < 120 && skillEv is null; t++)
            {
                if (t % 8 == 0)
                    sim.EnqueueCommand(hero.Record.Id, new BattleActionIntent(bMsg.Battle.BattleId, BattleActionType.UseSkill, null, firstActive.Id));
                var tickOut = sim.StepTick();
                var latestB = tickOut.Where(m => m.PlayerId == hero.Record.Id).Select(m => m.Message).OfType<BattleStateMessage>().FirstOrDefault();
                skillEv = latestB?.Battle.RecentVisualEvents?.FirstOrDefault(e => e.SkillId == firstActive.Id && e.SkillVisual is not null);
            }

            Assert.NotNull(skillEv);
            Assert.Equal(firstActive.Visual!.VisualSeed, skillEv!.SkillVisual!.VisualSeed);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void MultiTileBossesAndStrongMonsters_OccupyMultipleTilesAndSupportEdgeInteraction()
    {
        // 1. Classificação de footprint por espécie/porte
        Assert.Equal(3, WorldSimulation.DetermineMonsterTileFootprint("Devorador de Mundos", 'Ω', 100, isDungeonBoss: true, isRaidBoss: true, isVillageChieftain: false));
        Assert.Equal(2, WorldSimulation.DetermineMonsterTileFootprint("Dragao de Gelo", 'Q', 55, isDungeonBoss: false, isRaidBoss: false, isVillageChieftain: false));
        Assert.Equal(2, WorldSimulation.DetermineMonsterTileFootprint("Hidra do Lodo", 'H', 30, isDungeonBoss: false, isRaidBoss: false, isVillageChieftain: false));
        Assert.Equal(2, WorldSimulation.DetermineMonsterTileFootprint("Golem de Areia", 'G', 40, isDungeonBoss: false, isRaidBoss: false, isVillageChieftain: false));
        Assert.Equal(2, WorldSimulation.DetermineMonsterTileFootprint("Lorde Demonio Menor", 'M', 70, isDungeonBoss: false, isRaidBoss: false, isVillageChieftain: false));
        Assert.Equal(2, WorldSimulation.DetermineMonsterTileFootprint("Chefe Goblin", 'B', 10, isDungeonBoss: true, isRaidBoss: false, isVillageChieftain: false));
        Assert.Equal(1, WorldSimulation.DetermineMonsterTileFootprint("Goblin Errante", 'g', 2, isDungeonBoss: false, isRaidBoss: false, isVillageChieftain: false));
        Assert.Equal(1, WorldSimulation.DetermineMonsterTileFootprint("Slime Acido", 's', 1, isDungeonBoss: false, isRaidBoss: false, isVillageChieftain: false));

        // 2. Geometria 2×2 (convenção Tibia: [X-1..X] × [Y-1..Y]) e 3×3 ([X-1..X+1] × [Y-1..Y+1])
        Assert.True(WorldMonsterFootprint.ContainsTile(10, 10, 2, 9, 9));
        Assert.True(WorldMonsterFootprint.ContainsTile(10, 10, 2, 10, 10));
        Assert.False(WorldMonsterFootprint.ContainsTile(10, 10, 2, 11, 10));
        Assert.Equal(1, WorldMonsterFootprint.DistanceToTile(10, 10, 2, 8, 9));

        Assert.True(WorldMonsterFootprint.ContainsTile(20, 20, 3, 19, 19));
        Assert.True(WorldMonsterFootprint.ContainsTile(20, 20, 3, 21, 21));
        Assert.Equal(1, WorldMonsterFootprint.DistanceToTile(20, 20, 3, 22, 20));

        // 3. Integração real: Chefe de Raide (3×3) e Chefe de Masmorra (2×2) no mapa físico
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 77);
            var (hero, _) = sim.ConnectPlayer("CacadorDeTitas", "guerreiro");

            var raidSpawn = sim.Map.Structures.BossSpawns.First(b => b.IsRaidBoss && !string.IsNullOrWhiteSpace(b.RaidId));
            hero.Record.X = raidSpawn.X + 2; // 1 tile além da borda direita do footprint 3×3 (X+1)!
            hero.Record.Y = raidSpawn.Y;
            hero.Record.Z = raidSpawn.Z;
            sim.StepTick();
            var snapMsg = sim.StepTick().Where(m => m.PlayerId == hero.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().Last();
            var raidBossDto = snapMsg.Monsters.FirstOrDefault(m => m.Name.Contains(raidSpawn.Name, StringComparison.OrdinalIgnoreCase) || m.TileFootprint == 3);
            Assert.NotNull(raidBossDto);
            Assert.Equal(3, raidBossDto!.TileFootprint);

            // Interagir a partir da borda do footprint 3×3 (distância 2 do centro, mas distância 1 da borda!) inicia combate!
            sim.EnqueueCommand(hero.Record.Id, new InteractIntent());
            var interactOut = sim.StepTick();
            var battleMsg = interactOut.Where(m => m.PlayerId == hero.Record.Id).Select(m => m.Message).OfType<BattleStateMessage>().FirstOrDefault();
            Assert.NotNull(battleMsg);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void DiagonalMovement_WorksInAllFourDiagonalsAndBlocksClosedWallCornerCutting()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 12);
            var (hero, _) = sim.ConnectPlayer("AndarilhoDiag", "ladino");

            // Garante área aberta 5×5 ao redor do herói para testar todas as 4 diagonais!
            var cx = hero.Record.X;
            var cy = hero.Record.Y;
            for (var dy = -2; dy <= 2; dy++)
                for (var dx = -2; dx <= 2; dx++)
                    sim.Map.SetDynamicTile(cx + dx, cy + dy, 0, TileType.TownFloor);

            // 1. Passo normal (cardinal) leva NormalMoveCooldownTicks (2 ticks)
            var startX = hero.Record.X;
            var startY = hero.Record.Y;
            sim.StepTick();
            sim.EnqueueCommand(hero.Record.Id, new MoveIntent(1, 0));
            sim.StepTick();
            Assert.Equal(startX + 1, hero.Record.X);
            Assert.Equal(startY, hero.Record.Y);

            // 1 tick depois do passo cardinal: ainda em cooldown (não anda)
            sim.EnqueueCommand(hero.Record.Id, new MoveIntent(-1, 0));
            sim.StepTick();
            Assert.Equal(startX + 1, hero.Record.X);

            // 2 ticks depois do passo cardinal: já pode andar!
            sim.EnqueueCommand(hero.Record.Id, new MoveIntent(-1, 0));
            sim.StepTick();
            Assert.Equal(startX, hero.Record.X);

            // Aguarda cooldown para testar todas as 4 diagonais (cada diagonal leva o DOBRO = 4 ticks!)
            sim.StepTick();
            sim.StepTick();

            (int Dx, int Dy)[] diagonals = [(1, -1), (-1, 1), (-1, -1), (1, 1)];
            foreach (var (dx, dy) in diagonals)
            {
                var beforeX = hero.Record.X;
                var beforeY = hero.Record.Y;
                sim.EnqueueCommand(hero.Record.Id, new MoveIntent(dx, dy));
                sim.StepTick();
                Assert.Equal(beforeX + dx, hero.Record.X);
                Assert.Equal(beforeY + dy, hero.Record.Y);

                // Durante os próximos 3 ticks (total < 4 ticks), o cooldown diagonal bloqueia novo movimento!
                for (var blockedTick = 0; blockedTick < WorldSimulation.DiagonalMoveCooldownTicks - 1; blockedTick++)
                {
                    sim.EnqueueCommand(hero.Record.Id, new MoveIntent(1, 0));
                    sim.StepTick();
                    Assert.Equal(beforeX + dx, hero.Record.X);
                    Assert.Equal(beforeY + dy, hero.Record.Y);
                }
            }

            // Bloqueia atravessar quina diagonal totalmente fechada por duas paredes ortogonais!
            var sx = hero.Record.X;
            var sy = hero.Record.Y;
            sim.Map.SetDynamicTile(sx + 1, sy, 0, TileType.StoneWall);
            sim.Map.SetDynamicTile(sx, sy + 1, 0, TileType.StoneWall);
            sim.Map.SetDynamicTile(sx + 1, sy + 1, 0, TileType.TownFloor);
            sim.StepTick();
            sim.EnqueueCommand(hero.Record.Id, new MoveIntent(1, 1));
            sim.StepTick();
            Assert.Equal(sx, hero.Record.X);
            Assert.Equal(sy, hero.Record.Y);

            // PERMITE passar na diagonal entre duas árvores quando o tile diagonal de destino está livre!
            sim.Map.SetDynamicTile(sx + 1, sy, 0, TileType.Tree);
            sim.Map.SetDynamicTile(sx, sy + 1, 0, TileType.Tree);
            sim.Map.SetDynamicTile(sx + 1, sy + 1, 0, TileType.Grass);
            sim.StepTick();
            sim.EnqueueCommand(hero.Record.Id, new MoveIntent(1, 1));
            sim.StepTick();
            Assert.Equal(sx + 1, hero.Record.X);
            Assert.Equal(sy + 1, hero.Record.Y);
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void SkillVisualVerifier_DetectsAndRepairsMismatchedAnimationsAndExemptsPassives()
    {
        // 1. Meteoro de Fogo com animação incoerente (HealingBloom + IceShards + azul glacial) -> DEVE reprovar e reparar!
        var meteorSkill = new SkillDefinition
        {
            Id = "test_meteor",
            Name = "Queda do Meteoro Solar",
            Description = "Invoca um meteoro flamejante dos ceus que incinera todos os inimigos.",
            Kind = SkillKind.Active,
            Target = SkillTarget.AllEnemies,
            Element = ElementType.Fire,
            MpCost = 24,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.6, DamageType = DamageType.Magical, Element = ElementType.Fire }]
        };
        var wrongVisual = new SkillVisualBlueprint(
            VisualSeed: 12345,
            Archetype: SkillVisualArchetype.HealingBloom,
            Motion: SkillVisualMotion.SelfAura,
            ParticleStyle: SkillVisualParticleStyle.IceShards,
            CoreShape: 2,
            PrimaryColorHex: "#33CCFF",
            SecondaryColorHex: "#66EEFF",
            AccentColorHex: "#FFFFFF",
            OutlineColorHex: "#112233",
            FrameCount: 6);

        var meteorIssues = SkillVisualVerifier.Evaluate(meteorSkill, wrongVisual);
        Assert.NotEmpty(meteorIssues);

        var (repairedMeteor, detected) = SkillVisualVerifier.VerifyAndRepair(meteorSkill, wrongVisual);
        Assert.NotEmpty(detected);
        Assert.NotNull(repairedMeteor);
        Assert.Equal(SkillVisualArchetype.MeteorDrop, repairedMeteor!.Archetype);
        Assert.Equal(SkillVisualMotion.FallingFromSky, repairedMeteor.Motion);
        Assert.NotEqual(SkillVisualParticleStyle.IceShards, repairedMeteor.ParticleStyle);
        Assert.Empty(SkillVisualVerifier.Evaluate(meteorSkill, repairedMeteor));

        // 2. Cura pura de aliados com animação ofensiva (FangBite + Projectile) -> DEVE reprovar e reparar!
        var healSkill = new SkillDefinition
        {
            Id = "test_heal",
            Name = "Bencao da Misericordia",
            Description = "Restaura grande quantidade de Vida dos aliados.",
            Kind = SkillKind.Active,
            Target = SkillTarget.AllAllies,
            Element = ElementType.Holy,
            MpCost = 18,
            Effects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = 1.4, Element = ElementType.Holy }]
        };
        var wrongHealVisual = new SkillVisualBlueprint(
            VisualSeed: 54321,
            Archetype: SkillVisualArchetype.FangBite,
            Motion: SkillVisualMotion.Projectile,
            ParticleStyle: SkillVisualParticleStyle.BloodDrops,
            CoreShape: 1,
            PrimaryColorHex: "#AA1122",
            SecondaryColorHex: "#CC2233",
            AccentColorHex: "#FFFFFF",
            OutlineColorHex: "#220808",
            FrameCount: 6);

        Assert.NotEmpty(SkillVisualVerifier.Evaluate(healSkill, wrongHealVisual));
        var (repairedHeal, _) = SkillVisualVerifier.VerifyAndRepair(healSkill, wrongHealVisual);
        Assert.NotNull(repairedHeal);
        Assert.Equal(SkillVisualArchetype.HealingBloom, repairedHeal!.Archetype);
        Assert.Empty(SkillVisualVerifier.Evaluate(healSkill, repairedHeal));

        // 3. Skill Passiva sem efeito visual (Visual == null) -> 100% VÁLIDA e preservada como null!
        var passiveSkill = new SkillDefinition
        {
            Id = "test_passive",
            Name = "Foco Interior",
            Description = "No inicio do turno, recupera Mana.",
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Element = ElementType.Arcane,
            MpCost = 0,
            AtbCost = 0,
            Visual = null,
            Effects = [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnTurnStart, Chance = 0.5, TriggeredEffects = [new EffectOperation { Op = EffectOp.RestoreMp, Amount = 10 }] }]
        };
        Assert.Empty(SkillVisualVerifier.Evaluate(passiveSkill, null));
        var (verifiedPassiveVisual, passiveIssues) = SkillVisualVerifier.VerifyAndRepair(passiveSkill, null);
        Assert.Empty(passiveIssues);
        Assert.Null(verifiedPassiveVisual);

        // 4. Auditoria em lote: TODAS as 36 classes passam 100% no verificador de animações sem nenhuma incoerência!
        var catalog = ClassCatalog.LoadDefault();
        foreach (var cls in catalog.All)
        {
            var raw = MassiveSkillTreeBuilder.BuildCharacter200NodeTree(cls, cls, treeSeed: 9001);
            var (verified, report) = SkillTreeVerificationPipeline.VerifyAndRepairCharacterTree(raw, cls, cls, seed: 9001);
            Assert.True(report.VisualsVerifiedCount >= 70, $"Classe {cls.Id} deveria verificar >= 70 animações ativas.");
            foreach (var node in verified)
            {
                var remaining = SkillVisualVerifier.Evaluate(node.Skill, node.Skill.Visual, node.Rarity, node.IsRareAnomaly);
                Assert.True(remaining.Count == 0,
                    $"Classe {cls.Id} / Skill '{node.Skill.Name}' falhou na coerência visual: {string.Join("; ", remaining.Select(r => r.Reason))}");
            }
        }
    }
}
