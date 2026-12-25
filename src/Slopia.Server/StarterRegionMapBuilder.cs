using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

/// <summary>
/// Constrói a região inicial conectada em todos os 6 níveis verticais (Z = -3..+2 estilo Tibia):
/// - Z=0: Templo Seguro (PZ), estradas cardinais, rio com ponte, Bosque das Cinzas;
/// - Z=+1 -> Z=+2: Torre de Vigia Ocidental em X=-10, Y=0;
/// - Z=-1 -> Z=-2 -> Z=-3: Catacumbas Submersas até o Fosso da Fronteira Abissal (PvP Aberto).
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

        // 2. Estradas cardinais saindo dos 4 portões (preservando TownStone PZ nos portões X=±5 e Y=±4)
        for (var d = 5; d <= 26; d++)
        {
            if (d >= 6)
            {
                grid.SetTerrain(new TileCoord(d, 0, 0), TerrainTileKind.Road);
                grid.SetTerrain(new TileCoord(-d, 0, 0), TerrainTileKind.Road);
            }
            grid.SetTerrain(new TileCoord(0, d, 0), TerrainTileKind.Road);
            grid.SetTerrain(new TileCoord(0, -d, 0), TerrainTileKind.Road);
        }

        // 3. Rio Norte-Sul em X=14..15 com ponte em Y=-1..+1
        for (var y = -24; y <= 24; y++)
        {
            var isBridge = y is >= -1 and <= 1;
            grid.SetTerrain(new TileCoord(14, y, 0), isBridge ? TerrainTileKind.WoodFloor : TerrainTileKind.Water);
            grid.SetTerrain(new TileCoord(15, y, 0), isBridge ? TerrainTileKind.WoodFloor : TerrainTileKind.Water);
        }

        // 4. Bosque e pilares táticos na superfície Z=0
        (int X, int Y)[] trees = [(8, -5), (9, 4), (11, -3), (18, -6), (19, 5), (-9, -6), (-11, 5)];
        foreach (var (tx, ty) in trees)
            grid.SetTerrain(new TileCoord(tx, ty, 0), TerrainTileKind.TreeBlocked);

        (int X, int Y)[] pillars = [(10, -2), (10, 2), (20, -2), (20, 2)];
        foreach (var (px, py) in pillars)
            grid.SetTerrain(new TileCoord(px, py, 0), TerrainTileKind.StoneWall);

        // 5. Torre de Vigia Ocidental: Z=0 (-12, 0) -> Z=+1 -> Z=+2
        BuildRoom(grid, minX: -16, maxX: -6, minY: -5, maxY: 5, z: 1, TerrainTileKind.WoodFloor);
        BuildRoom(grid, minX: -15, maxX: -7, minY: -4, maxY: 4, z: 2, TerrainTileKind.WoodFloor);
        grid.SetTerrain(new TileCoord(-12, 0, 0), TerrainTileKind.StairsUp);
        grid.SetTerrain(new TileCoord(-12, 0, 1), TerrainTileKind.StairsDown);
        grid.SetTerrain(new TileCoord(-9, 0, 1), TerrainTileKind.StairsUp);
        grid.SetTerrain(new TileCoord(-9, 0, 2), TerrainTileKind.StairsDown);

        // 6. Catacumbas Submersas & Fosso Abissal: Z=0 (22, 0) -> Z=-1 -> Z=-2 -> Z=-3
        BuildRoom(grid, minX: 14, maxX: 32, minY: -10, maxY: 10, z: -1, TerrainTileKind.DungeonFloor);
        BuildRoom(grid, minX: 16, maxX: 32, minY: -8, maxY: 8, z: -2, TerrainTileKind.DungeonFloor);
        BuildRoom(grid, minX: 16, maxX: 34, minY: -8, maxY: 10, z: -3, TerrainTileKind.DungeonFloor);

        grid.SetTerrain(new TileCoord(22, 0, 0), TerrainTileKind.StairsDown);
        grid.SetTerrain(new TileCoord(22, 0, -1), TerrainTileKind.StairsUp);

        grid.SetTerrain(new TileCoord(26, 2, -1), TerrainTileKind.StairsDown);
        grid.SetTerrain(new TileCoord(26, 2, -2), TerrainTileKind.StairsUp);

        grid.SetTerrain(new TileCoord(22, 4, -2), TerrainTileKind.StairsDown);
        grid.SetTerrain(new TileCoord(22, 4, -3), TerrainTileKind.StairsUp);

        // 7. Portais de Teleporte no Templo (Respawn) -> Arena de Treino e Área de Comércio
        grid.SetTerrain(WorldZonesAndTradeLayout.TempleToTrainingPortal, TerrainTileKind.TeleportPortal);
        grid.SetTerrain(WorldZonesAndTradeLayout.TempleToTradePortal, TerrainTileKind.TeleportPortal);

        // 8. Arena de Treino (fora de PZ para permitir testar todas as skills, combos e DPS nos Bonecos de Treino!)
        BuildRoom(grid, minX: 54, maxX: 66, minY: -6, maxY: 6, z: 0, TerrainTileKind.DungeonFloor);
        grid.SetTerrain(WorldZonesAndTradeLayout.TrainingReturnPortal, TerrainTileKind.TeleportPortal);

        // 9. Área de Comércio (Salão do Mercado em PZ seguro com 5 bancadas separadas por categoria de itens!)
        BuildRoom(grid, minX: -72, maxX: -46, minY: -7, maxY: 7, z: 0, TerrainTileKind.TownStone);
        grid.SetTerrain(WorldZonesAndTradeLayout.TradeReturnPortal, TerrainTileKind.TeleportPortal);
        foreach (var stall in WorldZonesAndTradeLayout.MerchantStalls)
        {
            foreach (var counterTile in stall.CounterTiles)
                grid.SetTerrain(counterTile, TerrainTileKind.ShopCounter);
        }
    }

    private static void BuildRoom(WorldGrid3D grid, int minX, int maxX, int minY, int maxY, sbyte z, TerrainTileKind floor)
    {
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var isWall = x == minX || x == maxX || y == minY || y == maxY;
                grid.SetTerrain(new TileCoord(x, y, z), isWall ? TerrainTileKind.StoneWall : floor);
            }
        }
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
