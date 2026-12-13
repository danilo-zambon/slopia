using Slopia.Core.Classes;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class WorldPolishV53Tests
{
    private static (string TempDir, WorldDatabase Db, ClassCatalog Classes) CreateTestEnv()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-v53-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "v53.db");
        return (tempDir, new WorldDatabase(dbPath), ClassCatalog.LoadDefault());
    }

    private static void CleanupDir(string dir)
    {
        if (Directory.Exists(dir))
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void PerTileBiomeViewport_MatchesExactWorldBiomePerTileAndNeverBleedsAcrossBorders()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 42);
            var (hero, init) = sim.ConnectPlayer("ExploradorBioma", "arqueiro");
            var snap = init.Select(m => m.Message).OfType<WorldSnapshotMessage>().First();

            Assert.NotNull(snap.ViewportTileRows);
            Assert.NotNull(snap.ViewportBiomeRows);
            Assert.Equal(snap.ViewportTileRows!.Length, snap.ViewportBiomeRows!.Length);

            var distinctBiomesSeen = new HashSet<BiomeType>();
            for (var ry = 0; ry < snap.ViewportBiomeRows.Length; ry++)
            {
                var row = snap.ViewportBiomeRows[ry];
                Assert.Equal(snap.ViewportTileRows[ry].Length, row.Length);
                for (var rx = 0; rx < row.Length; rx++)
                {
                    var decoded = (BiomeType)(row[rx] - 'a');
                    var actual = sim.Map.GetBiome(snap.ViewportOriginX + rx, snap.ViewportOriginY + ry, snap.CurrentZ);
                    Assert.Equal(actual, decoded);
                    distinctBiomesSeen.Add(decoded);
                }
            }

            // No viewport ao redor da Vila de Slopia já existem múltiplos biomas distintos (Town + Plains/Forest/Cherry)
            Assert.True(distinctBiomesSeen.Count >= 2, $"Esperado >= 2 biomas distintos no viewport, obtido {distinctBiomesSeen.Count}.");
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void CityRoads_ConnectDirectlyAndSeamlesslyAtAll12CityGatesWithZeroGap()
    {
        var map = new ProceduralMapGenerator(seed: 1337);
        static bool IsRoadOrBridge(TileType t) => t is TileType.Road or TileType.Bridge;

        foreach (var city in map.Cities)
        {
            var cx = city.Spawn.X;
            var cy = city.Spawn.Y;

            // Todos os 4 portões (3 tiles de largura cada) devem estar diretamente alinhados e ligados do lado de dentro e de fora!
            for (var d = -1; d <= 1; d++)
            {
                // Portão Leste
                Assert.True(IsRoadOrBridge(map.GetTile(city.MaxX, cy + d, 0)), $"{city.Name}: portão leste interno ({city.MaxX},{cy + d}) deve ser estrada.");
                Assert.True(IsRoadOrBridge(map.GetTile(city.MaxX + 1, cy + d, 0)), $"{city.Name}: estrada externa leste ({city.MaxX + 1},{cy + d}) desconectada!");
                Assert.True(IsRoadOrBridge(map.GetTile(city.MaxX + 2, cy + d, 0)), $"{city.Name}: continuação leste ({city.MaxX + 2},{cy + d}) desconectada!");

                // Portão Oeste
                Assert.True(IsRoadOrBridge(map.GetTile(city.MinX, cy + d, 0)), $"{city.Name}: portão oeste interno ({city.MinX},{cy + d}) deve ser estrada.");
                Assert.True(IsRoadOrBridge(map.GetTile(city.MinX - 1, cy + d, 0)), $"{city.Name}: estrada externa oeste ({city.MinX - 1},{cy + d}) desconectada!");
                Assert.True(IsRoadOrBridge(map.GetTile(city.MinX - 2, cy + d, 0)), $"{city.Name}: continuação oeste ({city.MinX - 2},{cy + d}) desconectada!");

                // Portão Norte
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MinY, 0)), $"{city.Name}: portão norte interno ({cx + d},{city.MinY}) deve ser estrada.");
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MinY - 1, 0)), $"{city.Name}: estrada externa norte ({cx + d},{city.MinY - 1}) desconectada!");
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MinY - 2, 0)), $"{city.Name}: continuação norte ({cx + d},{city.MinY - 2}) desconectada!");

                // Portão Sul
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MaxY, 0)), $"{city.Name}: portão sul interno ({cx + d},{city.MaxY}) deve ser estrada.");
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MaxY + 1, 0)), $"{city.Name}: estrada externa sul ({cx + d},{city.MaxY + 1}) desconectada!");
                Assert.True(IsRoadOrBridge(map.GetTile(cx + d, city.MaxY + 2, 0)), $"{city.Name}: continuação sul ({cx + d},{city.MaxY + 2}) desconectada!");
            }
        }
    }

    [Fact]
    public void Npcs_ExistOutsideCitiesAndWanderNaturallyWithinRadius()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var sim = new WorldSimulation(db, classes, mapSeed: 1337, rngSeed: 99);
            var (hero, init) = sim.ConnectPlayer("ObservadorNpc", "bardo");
            var initialSnap = init.Select(m => m.Message).OfType<WorldSnapshotMessage>().First();

            var npcs = initialSnap.Npcs ?? [];
            Assert.NotEmpty(npcs);

            // Existem poucos NPCs fora das cidades (entre 3 e 10) em tiles caminháveis e com sprites verificadas!
            var wildernessNpcs = npcs.Where(n => sim.Map.GetBiome(n.X, n.Y, n.Z) != BiomeType.Town).ToList();
            Assert.True(wildernessNpcs.Count is >= 3 and <= 10, $"Esperado poucos NPCs fora das cidades (3..10), obtido {wildernessNpcs.Count}.");
            Assert.All(wildernessNpcs, n =>
            {
                Assert.True(sim.Map.IsWalkable(n.X, n.Y, n.Z), $"NPC selvagem '{n.Name}' nasceu em tile não caminhável!");
                Assert.NotNull(n.Sprite);
                Assert.True(n.Sprite!.VerifiedByAi);
            });

            var startPositions = npcs.ToDictionary(n => n.Id, n => (n.X, n.Y));

            // Avança 300 ticks (~15 segundos simulados) e verifica que os NPCs realmente caminham!
            WorldSnapshotMessage? latestSnap = null;
            for (var t = 0; t < 300; t++)
            {
                var outbox = sim.StepTick();
                var s = outbox.Where(m => m.PlayerId == hero.Record.Id).Select(m => m.Message).OfType<WorldSnapshotMessage>().LastOrDefault();
                if (s is not null) latestSnap = s;
            }

            Assert.NotNull(latestSnap?.Npcs);
            var movedCount = latestSnap!.Npcs!.Count(n => startPositions.TryGetValue(n.Id, out var sp) && (sp.X != n.X || sp.Y != n.Y));
            Assert.True(movedCount >= 3, $"Esperado que vários NPCs caminhassem ao longo do tempo, mas apenas {movedCount} se moveram.");

            // Todos os NPCs permaneceram em tiles caminháveis e dentro de uma distância razoável do seu ponto inicial
            foreach (var n in latestSnap.Npcs!)
            {
                Assert.True(sim.Map.IsWalkable(n.X, n.Y, n.Z), $"NPC '{n.Name}' entrou em tile não caminhável ({n.X},{n.Y})!");
                var sp = startPositions[n.Id];
                Assert.True(Math.Abs(n.X - sp.X) + Math.Abs(n.Y - sp.Y) <= 8, $"NPC '{n.Name}' afastou-se demais do ponto inicial.");
            }
        }
        finally
        {
            CleanupDir(dir);
        }
    }

    [Fact]
    public void WorldStructures_AreNaturallySpreadOutAndRemain100PercentAccessible()
    {
        var map = new ProceduralMapGenerator(seed: 1337);
        Assert.True(map.AccessibilityReport.AllStructuresAccessible);

        // Cidades bem espaçadas no continente (>= 95 tiles entre centros)
        var c0 = map.Cities[0].Spawn;
        var c1 = map.Cities[1].Spawn;
        var c2 = map.Cities[2].Spawn;
        Assert.True(c0.ManhattanDistance(c1) >= 100);
        Assert.True(c1.ManhattanDistance(c2) >= 100);

        // Nenhuma estrutura externa aglomerada colada nos portões imediatos da Vila de Slopia!
        var externalStructures = map.Structures.Structures.Where(s => s.Kind != StructureKind.City).ToList();
        Assert.All(externalStructures, s =>
        {
            var dist = Math.Abs(s.CenterX - c0.X) + Math.Abs(s.CenterY - c0.Y);
            Assert.True(dist >= 40, $"Estrutura '{s.Name}' está muito próxima da Vila de Slopia (dist={dist}).");
        });
    }
}
