using Slopia.Core.Classes;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class ViewportDeltaAndOptimizationTests
{
    [Fact]
    public void WorldSimulation_ViewportDelta_OmitsUnchangedRows_AndResendsOnMoveFloorOrTileMutation()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_vp_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var (player, initialOutbox) = sim.ConnectPlayer("Otimizador1", "guerreiro");
            var firstSnap = initialOutbox.Select(o => o.Message).OfType<WorldSnapshotMessage>().First();
            Assert.NotNull(firstSnap.ViewportTileRows);
            Assert.NotNull(firstSnap.ViewportBiomeRows);
            Assert.False(firstSnap.ViewportDeltaUnchanged);

            // 1. Parado no mesmo tile e sem mutação de mapa: próximo snapshot periódico omite ViewportTileRows/ViewportBiomeRows!
            WorldSnapshotMessage? idleSnap = null;
            for (var i = 0; i < 6 && idleSnap is null; i++)
            {
                var tickOut = sim.StepTick();
                idleSnap = tickOut.Where(o => o.PlayerId == player.Record.Id)
                    .Select(o => o.Message)
                    .OfType<WorldSnapshotMessage>()
                    .FirstOrDefault();
            }
            Assert.NotNull(idleSnap);
            Assert.True(idleSnap!.ViewportDeltaUnchanged);
            Assert.Null(idleSnap.ViewportTileRows);
            Assert.Null(idleSnap.ViewportBiomeRows);

            // 2. Ao mutar um tile dinâmico no mapa (ex: abrir baú/porta/evento), TileRevision sobe e força reenvio completo!
            sim.Map.SetDynamicTile(player.Record.X + 1, player.Record.Y, player.Record.Z, TileType.Campfire);
            WorldSnapshotMessage? mutatedSnap = null;
            for (var i = 0; i < 6 && mutatedSnap is null; i++)
            {
                var tickOut = sim.StepTick();
                mutatedSnap = tickOut.Where(o => o.PlayerId == player.Record.Id)
                    .Select(o => o.Message)
                    .OfType<WorldSnapshotMessage>()
                    .FirstOrDefault();
            }
            Assert.NotNull(mutatedSnap);
            Assert.False(mutatedSnap!.ViewportDeltaUnchanged);
            Assert.NotNull(mutatedSnap.ViewportTileRows);

            // 3. Ao mover o jogador para um tile adjacente caminhável, reenvia o novo viewport!
            var dirs = new (int Dx, int Dy)[] { (0, 1), (0, -1), (1, 0), (-1, 0) };
            var (mdx, mdy) = dirs.First(d => sim.Map.IsWalkable(player.Record.X + d.Dx, player.Record.Y + d.Dy, player.Record.Z));
            sim.EnqueueCommand(player.Record.Id, new MoveIntent(mdx, mdy));
            WorldSnapshotMessage? moveSnap = null;
            for (var i = 0; i < 6 && moveSnap is null; i++)
            {
                var moveOut = sim.StepTick();
                moveSnap = moveOut.Where(o => o.PlayerId == player.Record.Id)
                    .Select(o => o.Message)
                    .OfType<WorldSnapshotMessage>()
                    .FirstOrDefault();
            }
            Assert.NotNull(moveSnap);
            Assert.False(moveSnap!.ViewportDeltaUnchanged);
            Assert.NotNull(moveSnap.ViewportTileRows);

            // 4. Ao trocar o andar Z, reenvia o viewport do novo andar!
            player.Record.Z = -1;
            WorldSnapshotMessage? floorSnap = null;
            for (var i = 0; i < 6 && floorSnap is null; i++)
            {
                var tickOut = sim.StepTick();
                floorSnap = tickOut.Where(o => o.PlayerId == player.Record.Id)
                    .Select(o => o.Message)
                    .OfType<WorldSnapshotMessage>()
                    .FirstOrDefault();
            }
            Assert.NotNull(floorSnap);
            Assert.Equal(-1, floorSnap!.CurrentZ);
            Assert.False(floorSnap.ViewportDeltaUnchanged);
            Assert.NotNull(floorSnap.ViewportTileRows);

            sim.DisconnectPlayer(player.Record.Id);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
