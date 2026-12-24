using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

/// <summary>
/// Constrói a região inicial multi-andar estilo Tibia (Templo PZ seguro, muralhas com portões,
/// estradas, bosques, rio com ponte e escadas para masmorra subterrânea Z=-1).
/// </summary>
public static class StarterRegionMapBuilder
{
    public static readonly TileCoord TempleSpawn = new(0, 0, 0);

    public static void PopulateStarterRegion(WorldGrid3D grid)
    {
        // 1. Templo Seguro (Protection Zone) em X=-5..+5, Y=-4..+4, Z=0
        for (var y = -4; y <= 4; y++)
        {
            for (var x = -5; x <= 5; x++)
            {
                var isWall = x == -5 || x == 5 || y == -4 || y == 4;
                var isGate = (x == 0 && (y == -4 || y == 4)) || (y == 0 && (x == -5 || x == 5));
                grid.SetTerrain(new TileCoord(x, y, 0), isWall && !isGate ? TerrainTileKind.StoneWall : TerrainTileKind.TownStone);
            }
        }

        // 2. Estradas cardinais saindo dos 4 portões do templo
        for (var d = 5; d <= 26; d++)
        {
            grid.SetTerrain(new TileCoord(d, 0, 0), TerrainTileKind.Road);
            grid.SetTerrain(new TileCoord(-d, 0, 0), TerrainTileKind.Road);
            grid.SetTerrain(new TileCoord(0, d, 0), TerrainTileKind.Road);
            grid.SetTerrain(new TileCoord(0, -d, 0), TerrainTileKind.Road);
        }

        // 3. Rio Norte-Sul em X=14 com ponte em Y=-1..+1
        for (var y = -24; y <= 24; y++)
        {
            var isBridge = y is >= -1 and <= 1;
            grid.SetTerrain(new TileCoord(14, y, 0), isBridge ? TerrainTileKind.WoodFloor : TerrainTileKind.Water);
            grid.SetTerrain(new TileCoord(15, y, 0), isBridge ? TerrainTileKind.WoodFloor : TerrainTileKind.Water);
        }

        // 4. Bosque com árvores e pilares de cobertura tática (LoS) nas áreas de caça
        (int X, int Y)[] trees = [(8, -5), (9, 4), (11, -3), (18, -6), (19, 5), (-9, -6), (-11, 5)];
        foreach (var (tx, ty) in trees)
            grid.SetTerrain(new TileCoord(tx, ty, 0), TerrainTileKind.TreeBlocked);

        (int X, int Y)[] pillars = [(10, -2), (10, 2), (20, -2), (20, 2)];
        foreach (var (px, py) in pillars)
            grid.SetTerrain(new TileCoord(px, py, 0), TerrainTileKind.StoneWall);

        // 5. Entrada de Masmorra em (22, 0, 0) -> Z = -1
        grid.SetTerrain(new TileCoord(22, 0, 0), TerrainTileKind.StairsDown);

        for (var y = -10; y <= 10; y++)
        {
            for (var x = 14; x <= 32; x++)
            {
                var border = x == 14 || x == 32 || y == -10 || y == 10;
                grid.SetTerrain(new TileCoord(x, y, -1), border ? TerrainTileKind.StoneWall : TerrainTileKind.DungeonFloor);
            }
        }
        grid.SetTerrain(new TileCoord(22, 0, -1), TerrainTileKind.StairsUp);
    }

    public static TileCoord FindFreeSpawnNear(WorldGrid3D grid, TileCoord center, byte footprintW = 1, byte footprintH = 1)
    {
        for (var radius = 0; radius <= 6; radius++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                for (var dx = -radius; dx <= radius; dx++)
                {
                    var candidate = new TileCoord(center.X + dx, center.Y + dy, center.Z);
                    var free = true;
                    for (var fy = 0; fy < footprintH && free; fy++)
                    {
                        for (var fx = 0; fx < footprintW && free; fx++)
                        {
                            var cell = new TileCoord(candidate.X + fx, candidate.Y + fy, candidate.Z);
                            if (!grid.IsWalkableTerrain(cell) || grid.GetOccupyingEntityId(cell).HasValue)
                                free = false;
                        }
                    }
                    if (free)
                        return candidate;
                }
            }
        }

        return center;
    }
}
