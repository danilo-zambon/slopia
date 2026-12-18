using Slopia.Core.Models;
using Xunit;

namespace Slopia.Tests;

public sealed class WorldDecorCollisionTests
{
    [Theory]
    [InlineData(WorldDecorKind.BarrelWood, true)]
    [InlineData(WorldDecorKind.BarrelLarge, true)]
    [InlineData(WorldDecorKind.CrateWood, true)]
    [InlineData(WorldDecorKind.WoodTable, true)]
    [InlineData(WorldDecorKind.Bookshelf, true)]
    [InlineData(WorldDecorKind.BenchWood, true)]
    [InlineData(WorldDecorKind.StreetLamp, true)]
    [InlineData(WorldDecorKind.FallenLog, true)]
    [InlineData(WorldDecorKind.CactusTall, true)]
    [InlineData(WorldDecorKind.BerryBush, true)]
    [InlineData(WorldDecorKind.FlowerBlue, false)]
    [InlineData(WorldDecorKind.FernPlant, false)]
    [InlineData(WorldDecorKind.Pebbles, false)]
    [InlineData(WorldDecorKind.MushroomRed, false)]
    [InlineData(WorldDecorKind.SpiderWeb, false)]
    [InlineData(WorldDecorKind.LilyPad, false)]
    public void IsBlockingDecor_ClassifiesSolidVsPassableObjects(WorldDecorKind kind, bool expectedBlocking)
    {
        Assert.Equal(expectedBlocking, WorldDecorCatalog.IsBlockingDecor(kind));
    }

    [Fact]
    public void TryPickDecor_NeverSpawnsBlockingObjectAdjacentToDoorsOrStairs()
    {
        TileType GetGridWithDoor(int x, int y)
        {
            if (x == 10 && y == 10) return TileType.Door;
            if (y == 10) return TileType.WoodWall;
            return TileType.HouseFloor;
        }

        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var blocked = WorldDecorCatalog.IsTileBlockedByDecor(GetGridWithDoor, 10 + dx, 10 + dy, 0);
                Assert.False(blocked, $"Tile ({10 + dx},{10 + dy}) adjacent to Door must never be blocked by decor.");
            }
        }
    }

    [Fact]
    public void TryPickDecor_RoadsAlwaysRemainClearAndWalkable()
    {
        for (var x = -20; x <= 20; x++)
        {
            Assert.False(WorldDecorCatalog.IsTileBlockedByDecor((_, _) => TileType.Road, x, 0, 0));
        }
    }
}
