using Slopia.Core.Classes;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class TibiaMultiFloorViewportTests
{
    [Fact]
    public void WorldSnapshot_ShouldIncludeBelowFloorRowsOnlyWhenPlayerIsElevatedAboveGround()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_multifloor_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var (player, initialOutbox) = sim.ConnectPlayer("TorreTester", "guerreiro");
            var snapZ0 = initialOutbox.Select(o => o.Message).OfType<WorldSnapshotMessage>().First();

            // No térreo (Z = 0), não envia ViewportBelowTileRows (economiza banda!)
            Assert.Equal(0, snapZ0.CurrentZ);
            Assert.NotNull(snapZ0.ViewportTileRows);
            Assert.Null(snapZ0.ViewportBelowTileRows);

            // Ao subir para Z = +1 (torre/muralha/2º andar), o servidor envia ViewportBelowTileRows (Z - 1)
            // para renderização diagonal em cascata estilo Tibia!
            player.Record.Z = 1;
            WorldSnapshotMessage? snapZ1 = null;
            for (var i = 0; i < 6 && snapZ1 is null; i++)
            {
                var tickOut = sim.StepTick();
                snapZ1 = tickOut.Where(o => o.PlayerId == player.Record.Id)
                    .Select(o => o.Message)
                    .OfType<WorldSnapshotMessage>()
                    .FirstOrDefault();
            }

            Assert.NotNull(snapZ1);
            Assert.Equal(1, snapZ1!.CurrentZ);
            Assert.False(snapZ1.ViewportDeltaUnchanged);
            Assert.NotNull(snapZ1.ViewportTileRows);
            Assert.NotNull(snapZ1.ViewportBelowTileRows);
            Assert.Equal(snapZ1.ViewportTileRows!.Length, snapZ1.ViewportBelowTileRows!.Length);

            // Parado em Z = +1, próximo tick usa delta-cache sem reenviar ambos os viewports
            WorldSnapshotMessage? snapZ1Idle = null;
            for (var i = 0; i < 6 && snapZ1Idle is null; i++)
            {
                var tickOut = sim.StepTick();
                snapZ1Idle = tickOut.Where(o => o.PlayerId == player.Record.Id)
                    .Select(o => o.Message)
                    .OfType<WorldSnapshotMessage>()
                    .FirstOrDefault();
            }

            Assert.NotNull(snapZ1Idle);
            Assert.True(snapZ1Idle!.ViewportDeltaUnchanged);
            Assert.Null(snapZ1Idle.ViewportBelowTileRows);

            // No subsolo (Z = -1), não envia andar abaixo
            player.Record.Z = -1;
            WorldSnapshotMessage? snapSub = null;
            for (var i = 0; i < 6 && snapSub is null; i++)
            {
                var tickOut = sim.StepTick();
                snapSub = tickOut.Where(o => o.PlayerId == player.Record.Id)
                    .Select(o => o.Message)
                    .OfType<WorldSnapshotMessage>()
                    .FirstOrDefault();
            }

            Assert.NotNull(snapSub);
            Assert.Equal(-1, snapSub!.CurrentZ);
            Assert.Null(snapSub.ViewportBelowTileRows);

            sim.DisconnectPlayer(player.Record.Id);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
