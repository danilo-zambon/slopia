using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class WorldPhase2DungeonsAndRaidsTests
{
    [Fact]
    public void OpenWorld_Dungeon_Unlocks_Key_Doors_And_Solves_Puzzles_Without_Instancing()
    {
        var repoRoot = FindRepoRoot();
        var content = ContentBundleCompiler.LoadFromDirectory(Path.Combine(repoRoot, "data"));
        var grid = new WorldGrid3D();
        _ = ProceduralWorldGenerator.GenerateWorld(grid, content, 0x510B1A2026UL);

        var controller = new OpenWorldDungeonController(grid, content.OpenWorldDungeons.Values);
        var doorSpec = content.OpenWorldDungeons["crypt_of_dread"].KeyDoors[0];
        var puzzleSpec = content.OpenWorldDungeons["crypt_of_dread"].Puzzles[0];

        // Porta e portão começam fechados no mundo aberto
        Assert.False(grid.IsWalkableTerrain(doorSpec.Position));
        Assert.False(grid.IsWalkableTerrain(puzzleSpec.GateTile));

        var player = new LiveActorState { EntityId = 10, CharacterId = "hero1", Name = "Aventureiro", Level = 25 };

        // Sem chave -> bloqueado
        var failUnlock = controller.TryUnlockDoor(player, doorSpec.DoorId);
        Assert.False(failUnlock.Opened);

        // Com chave -> destranca diretamente no grid compartilhado
        player.CarriedItems.Add(new OwnedItemStack("key_inst_1", doorSpec.RequiredKeyItemId, 1, null));
        var okUnlock = controller.TryUnlockDoor(player, doorSpec.DoorId);
        Assert.True(okUnlock.Opened);
        Assert.True(grid.IsWalkableTerrain(doorSpec.Position));

        // Puzzle de 2 placas: pisar em ambas abre o portão
        foreach (var sw in puzzleSpec.SwitchTiles)
        {
            grid.SetTerrain(sw, TerrainTileKind.DungeonFloor);
            var markerBody = new SpatialEntityBody { EntityId = (ulong)(500 + sw.X + sw.Y), Position = sw };
            grid.TrySpawnEntity(markerBody);
            controller.StepPuzzles();
        }
        Assert.True(controller.IsPuzzleSolved(puzzleSpec.PuzzleId));
        Assert.True(grid.IsWalkableTerrain(puzzleSpec.GateTile));
    }

    [Fact]
    public void Instanced_Raid_Validates_Requirements_Phases_And_Persists_Time_Lockout()
    {
        var repoRoot = FindRepoRoot();
        var content = ContentBundleCompiler.LoadFromDirectory(Path.Combine(repoRoot, "data"));
        var store = new HotReloadContentStore(content);
        var tempDb = Path.Combine(Path.GetTempPath(), $"slopia_raid_{Guid.NewGuid():N}.db");

        try
        {
            var manager = new InstancedRaidManager(store, tempDb);
            var p1 = new LiveActorState { EntityId = 1, CharacterId = "char_a", Name = "A", Level = 30 };
            var p2 = new LiveActorState { EntityId = 2, CharacterId = "char_b", Name = "B", Level = 30 };

            // 1. Solo bloqueado (exige minPartySize = 2)
            var soloFail = manager.TryEnterRaidPortal("raid_citadel_of_despair", [p1]);
            Assert.False(soloFail.Entered);

            // 2. Grupo válido entra em instância isolada na Fase 1
            var now = new DateTimeOffset(2026, 12, 24, 21, 0, 0, TimeSpan.Zero);
            var okEnter = manager.TryEnterRaidPortal("raid_citadel_of_despair", [p1, p2], now);
            Assert.True(okEnter.Entered);
            Assert.NotNull(okEnter.Instance);
            Assert.Equal(1, okEnter.Instance!.CurrentPhaseNumber);

            // 3. Progressão para Fase 2 quando boss atinge <= 50% HP
            Assert.True(manager.TryAdvancePhase(okEnter.Instance.InstanceId, bossHpRatio: 0.45));
            Assert.Equal(2, okEnter.Instance.CurrentPhaseNumber);

            // 4. Conclusão entrega recompensas e aplica lockout persistido
            var done = manager.CompleteRaidAndApplyLockout(okEnter.Instance.InstanceId, now);
            Assert.True(done.Completed);
            Assert.True(done.GoldPerPlayer > 0);
            Assert.True(done.LockoutUntilUtc > now);

            // 5. Re-entrada durante o lockout é bloqueada; após expirar, é liberada!
            var lockedOut = manager.TryEnterRaidPortal("raid_citadel_of_despair", [p1, p2], now.AddHours(2));
            Assert.False(lockedOut.Entered);

            var unlockedAfter = manager.TryEnterRaidPortal("raid_citadel_of_despair", [p1, p2], done.LockoutUntilUtc.AddMinutes(1));
            Assert.True(unlockedAfter.Entered);
        }
        finally
        {
            try { File.Delete(tempDb); } catch { }
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Slopia.sln")))
                return dir.FullName;
        }
        throw new DirectoryNotFoundException("Slopia.sln não localizado.");
    }
}
