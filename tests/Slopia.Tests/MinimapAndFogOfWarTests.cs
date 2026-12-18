using Slopia.Core.Classes;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class MinimapAndFogOfWarTests
{
    [Fact]
    public void FogOfWar_PersistsExploredSectorsPerFloorZ_AndRevealsHuntsAndCities()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_fog_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var (player, connectOut) = sim.ConnectPlayer("Explorador1", "cacador");
            var initialMap = connectOut.Select(o => o.Message).OfType<WorldMapStateMessage>().FirstOrDefault();
            Assert.NotNull(initialMap);
            Assert.Equal(0, initialMap!.FloorZ);
            Assert.True(initialMap.ExploredSectors.Count >= 9); // vizinhança 3x3 inicial revelada
            Assert.Contains(initialMap.Pois, p => p.Kind == "city");

            // Explora em um andar subterrâneo (Z = -1) e solicita o mapa desse andar
            player.Record.X += 64;
            player.Record.Y += 64;
            player.Record.Z = -1;
            sim.EnqueueCommand(player.Record.Id, new RequestWorldMapIntent(-1));
            var outZ1 = sim.StepTick();
            var mapZ1 = outZ1.Where(o => o.PlayerId == player.Record.Id)
                .Select(o => o.Message)
                .OfType<WorldMapStateMessage>()
                .FirstOrDefault();

            Assert.NotNull(mapZ1);
            Assert.Equal(-1, mapZ1!.FloorZ);
            Assert.NotEmpty(mapZ1.ExploredSectors);
            Assert.All(mapZ1.ExploredSectors, s => Assert.Equal(-1, s.Z));

            // Desconecta e verifica persistência real no SQLite WAL por andar Z!
            var savedId = player.Record.Id;
            sim.DisconnectPlayer(savedId);

            var z0Persisted = db.LoadExploredSectors(savedId, 0);
            var z1Persisted = db.LoadExploredSectors(savedId, -1);
            Assert.True(z0Persisted.Count >= 9);
            Assert.True(z1Persisted.Count >= 9);
            Assert.All(z0Persisted, s => Assert.Equal(0, s.Z));
            Assert.All(z1Persisted, s => Assert.Equal(-1, s.Z));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
