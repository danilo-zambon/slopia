namespace Slopia.Core.Models;

public enum WorldDecorKind : byte
{
    PottedPlantFlower = 0,
    PottedPlantSprout = 1,
    CeramicVase = 2,
    BarrelWood = 3,
    BarrelLarge = 4,
    CrateWood = 5,
    CrateStacked = 6,
    WoodTable = 7,
    WoodChair = 8,
    VelvetChair = 9,
    BenchWood = 10,
    Bookshelf = 11,
    StreetLamp = 12,
    LogPile = 13,
    StoneWell = 14,
    SpiderWeb = 15,
    FlowerBlue = 16,
    FlowerWhite = 17,
    FlowerPurple = 18,
    FlowerRed = 19,
    LilyPad = 20,
    MushroomRed = 21,
    MushroomGold = 22,
    BerryBush = 23,
    LeafyBush = 24,
    FernPlant = 25,
    FallenLog = 26,
    Pebbles = 27,
    CrystalRock = 28,
    Bones = 29,
    CactusTall = 30,
    CactusCluster = 31
}

/// <summary>
/// Catálogo determinístico e compartilhado (Servidor Autoritativo + Cliente 60 FPS) de objetos decorativos do mundo
/// e suas regras de colisão física: barris, caixotes, mesas, cadeiras, estantes, bancos, postes, pilhas de lenha,
/// poços, rochas de cristal, troncos caídos, cactos, vasos e arbustos densos BLOQUEIAM passagem;
/// flores, samambaias, cogumelos, pedrinhas, vitórias-régias, teias e ossadas são atravessáveis.
/// </summary>
public static class WorldDecorCatalog
{
    public static bool IsBlockingDecor(WorldDecorKind kind) => kind switch
    {
        // Objetos sólidos com colisão física obrigatória!
        WorldDecorKind.BarrelWood or
        WorldDecorKind.BarrelLarge or
        WorldDecorKind.CrateWood or
        WorldDecorKind.CrateStacked or
        WorldDecorKind.WoodTable or
        WorldDecorKind.WoodChair or
        WorldDecorKind.VelvetChair or
        WorldDecorKind.BenchWood or
        WorldDecorKind.Bookshelf or
        WorldDecorKind.StreetLamp or
        WorldDecorKind.LogPile or
        WorldDecorKind.StoneWell or
        WorldDecorKind.CrystalRock or
        WorldDecorKind.FallenLog or
        WorldDecorKind.CactusTall or
        WorldDecorKind.CactusCluster or
        WorldDecorKind.PottedPlantFlower or
        WorldDecorKind.PottedPlantSprout or
        WorldDecorKind.CeramicVase or
        WorldDecorKind.BerryBush or
        WorldDecorKind.LeafyBush => true,

        // Vegetação baixa / chão atravessável
        _ => false
    };

    public static bool IsTileBlockedByDecor(Func<int, int, TileType> getTile, int mx, int my, int z)
    {
        if (!TryPickDecor(getTile, mx, my, z, out var kind, out _, out _))
            return false;
        return IsBlockingDecor(kind);
    }

    public static bool TryPickDecor(
        Func<int, int, TileType> getTile,
        int mx,
        int my,
        int z,
        out WorldDecorKind kind,
        out bool flipX,
        out float offsetX)
    {
        kind = default;
        flipX = false;
        offsetX = 0f;

        var tile = getTile(mx, my);
        if (tile is TileType.Road or TileType.Bridge or TileType.Dock or TileType.Water or TileType.DeepWater
            or TileType.Lava or TileType.VoidAir or TileType.StairsUp or TileType.StairsDown
            or TileType.TrapTile or TileType.FlowerBed or TileType.MineRail)
        {
            return false;
        }

        // Nunca gera decoração em cima de props sólidos/interativos
        if (IsOverhangingOrProtectedTile(tile))
            return false;

        var wallN = false;
        var wallS = false;
        var wallW = false;
        var wallE = false;

        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                var nt = getTile(mx + dx, my + dy);
                if (IsProtectedInteractive(nt))
                    return false;
                if (dx == 0 && dy == -1 && IsWallTile(nt)) wallN = true;
                else if (dx == 0 && dy == 1 && IsWallTile(nt)) wallS = true;
                else if (dx == -1 && dy == 0 && IsWallTile(nt)) wallW = true;
                else if (dx == 1 && dy == 0 && IsWallTile(nt)) wallE = true;
            }
        }

        var wallCount = (wallN ? 1 : 0) + (wallS ? 1 : 0) + (wallW ? 1 : 0) + (wallE ? 1 : 0);
        var adjacentWall = wallCount > 0;

        bool IsClearHouseFloorAt(int tx, int ty)
        {
            if (getTile(tx, ty) != TileType.HouseFloor) return false;
            for (var oy = -1; oy <= 1; oy++)
            {
                for (var ox = -1; ox <= 1; ox++)
                {
                    var nt = getTile(tx + ox, ty + oy);
                    if (IsProtectedInteractive(nt)) return false;
                    if (Math.Abs(ox) + Math.Abs(oy) == 1 && IsWallTile(nt)) return false;
                }
            }
            return true;
        }

        bool IsPairedDiningTableAnchor(int tx, int ty)
        {
            if (((tx & 1) != 0) || ((ty & 1) != 0)) return false;
            if (!IsClearHouseFloorAt(tx, ty)) return false;
            if (!IsClearHouseFloorAt(tx + 1, ty)) return false;
            var th = DeterministicHash(tx, ty, 7717 + z * 131);
            return (th % 1000) < 260;
        }

        var h = DeterministicHash(mx, my, 4919 + z * 131);
        var roll = h % 1000;
        var pick = (h / 1000) % 16;

        switch (tile)
        {
            case TileType.HouseFloor:
                if (IsPairedDiningTableAnchor(mx, my))
                {
                    kind = WorldDecorKind.WoodTable;
                    return true;
                }
                if (IsPairedDiningTableAnchor(mx + 1, my))
                {
                    kind = (DeterministicHash(mx + 1, my, 7717 + z * 131) & 1) == 0
                        ? WorldDecorKind.WoodChair
                        : WorldDecorKind.VelvetChair;
                    flipX = false;
                    offsetX = 0.16f;
                    return true;
                }
                if (IsPairedDiningTableAnchor(mx - 1, my))
                {
                    kind = (DeterministicHash(mx - 1, my, 7717 + z * 131) & 1) == 0
                        ? WorldDecorKind.WoodChair
                        : WorldDecorKind.VelvetChair;
                    flipX = true;
                    offsetX = -0.16f;
                    return true;
                }

                if (wallN && !wallS && roll < 220)
                {
                    if (wallW || wallE)
                    {
                        kind = (pick % 3) switch
                        {
                            0 => WorldDecorKind.PottedPlantFlower,
                            1 => WorldDecorKind.CeramicVase,
                            _ => WorldDecorKind.BarrelWood
                        };
                    }
                    else
                    {
                        kind = (pick % 3) switch
                        {
                            0 => WorldDecorKind.Bookshelf,
                            1 => WorldDecorKind.PottedPlantFlower,
                            _ => WorldDecorKind.BarrelWood
                        };
                    }
                    return true;
                }

                if ((wallW || wallE) && !wallN && !wallS && roll < 120)
                {
                    kind = (pick % 3) switch
                    {
                        0 => WorldDecorKind.BarrelWood,
                        1 => WorldDecorKind.CrateWood,
                        _ => WorldDecorKind.PottedPlantFlower
                    };
                    return true;
                }
                return false;

            case TileType.TownFloor:
                if (wallN && !wallS && roll < 210)
                {
                    kind = (pick % 6) switch
                    {
                        0 => WorldDecorKind.BenchWood,
                        1 => WorldDecorKind.PottedPlantFlower,
                        2 => WorldDecorKind.StreetLamp,
                        3 => WorldDecorKind.BarrelLarge,
                        4 => WorldDecorKind.LogPile,
                        _ => WorldDecorKind.CeramicVase
                    };
                    return true;
                }
                if ((wallW || wallE) && !wallN && roll < 150)
                {
                    kind = (pick % 5) switch
                    {
                        0 => WorldDecorKind.PottedPlantFlower,
                        1 => WorldDecorKind.PottedPlantSprout,
                        2 => WorldDecorKind.BarrelLarge,
                        3 => WorldDecorKind.CrateStacked,
                        _ => WorldDecorKind.StreetLamp
                    };
                    return true;
                }
                if (!adjacentWall && (mx & 3) == 0 && (my & 3) == 0 && roll < 140)
                {
                    kind = WorldDecorKind.StreetLamp;
                    return true;
                }
                return false;

            case TileType.Grass:
                if (roll >= 85) return false;
                kind = (pick % 8) switch
                {
                    0 => WorldDecorKind.FlowerBlue,
                    1 => WorldDecorKind.FlowerWhite,
                    2 => WorldDecorKind.FlowerRed,
                    3 => WorldDecorKind.BerryBush,
                    4 => WorldDecorKind.LeafyBush,
                    5 => WorldDecorKind.FernPlant,
                    6 => WorldDecorKind.MushroomRed,
                    _ => WorldDecorKind.Pebbles
                };
                return true;

            case TileType.JungleFloor:
                if (roll >= 115) return false;
                kind = (pick % 6) switch
                {
                    0 => WorldDecorKind.FernPlant,
                    1 => WorldDecorKind.BerryBush,
                    2 => WorldDecorKind.LeafyBush,
                    3 => WorldDecorKind.FallenLog,
                    4 => WorldDecorKind.MushroomGold,
                    _ => WorldDecorKind.FlowerRed
                };
                return true;

            case TileType.CherryGround:
                if (roll >= 95) return false;
                kind = (pick % 4) switch
                {
                    0 => WorldDecorKind.FlowerPurple,
                    1 => WorldDecorKind.FlowerRed,
                    2 => WorldDecorKind.FlowerWhite,
                    _ => WorldDecorKind.LeafyBush
                };
                return true;

            case TileType.Sand or TileType.SavannaGrass:
                if (roll >= 58) return false;
                kind = (pick % 4) switch
                {
                    0 => WorldDecorKind.CactusTall,
                    1 => WorldDecorKind.CactusCluster,
                    2 => WorldDecorKind.Bones,
                    _ => WorldDecorKind.Pebbles
                };
                return true;

            case TileType.Swamp:
                if (roll >= 90) return false;
                kind = (pick % 5) switch
                {
                    0 => WorldDecorKind.LilyPad,
                    1 => WorldDecorKind.FernPlant,
                    2 => WorldDecorKind.MushroomRed,
                    3 => WorldDecorKind.FallenLog,
                    _ => WorldDecorKind.Pebbles
                };
                return true;

            case TileType.MushroomFloor:
                if (roll >= 110) return false;
                kind = (pick % 4) switch
                {
                    0 => WorldDecorKind.MushroomRed,
                    1 => WorldDecorKind.MushroomGold,
                    2 => WorldDecorKind.FlowerPurple,
                    _ => WorldDecorKind.FernPlant
                };
                return true;

            case TileType.CaveFloor or TileType.DungeonFloor or TileType.RuinsFloor:
                if (wallCount >= 2 && roll < 260)
                {
                    kind = WorldDecorKind.SpiderWeb;
                    return true;
                }
                if (adjacentWall && roll < 155)
                {
                    kind = (pick % 4) switch
                    {
                        0 => WorldDecorKind.CrystalRock,
                        1 => WorldDecorKind.BarrelWood,
                        2 => WorldDecorKind.CrateWood,
                        _ => WorldDecorKind.Bones
                    };
                    return true;
                }
                if (!adjacentWall && roll < 42)
                {
                    kind = (pick % 3) switch
                    {
                        0 => WorldDecorKind.Pebbles,
                        1 => WorldDecorKind.CrystalRock,
                        _ => WorldDecorKind.Bones
                    };
                    return true;
                }
                return false;

            case TileType.GraveyardSoil or TileType.AshGround or TileType.AbyssGround or TileType.PvpGround:
                if (roll >= 55) return false;
                kind = (pick % 3) switch
                {
                    0 => WorldDecorKind.Bones,
                    1 => WorldDecorKind.Pebbles,
                    _ => WorldDecorKind.CrystalRock
                };
                return true;

            case TileType.Snow:
                if (roll >= 42) return false;
                kind = (pick % 2) == 0 ? WorldDecorKind.Pebbles : WorldDecorKind.CrystalRock;
                return true;

            default:
                return false;
        }
    }

    private static bool IsWallTile(TileType t) =>
        t is TileType.StoneWall or TileType.WoodWall or TileType.CaveWall or TileType.Palisade;

    private static bool IsProtectedInteractive(TileType t) =>
        t is TileType.Door or TileType.StairsUp or TileType.StairsDown or TileType.DungeonPortal
            or TileType.Forge or TileType.Waystone or TileType.Fountain or TileType.Campfire
            or TileType.Altar or TileType.TreasureChest;

    private static bool IsOverhangingOrProtectedTile(TileType t) =>
        t is TileType.StoneWall or TileType.WoodWall or TileType.CaveWall or TileType.Cliff
            or TileType.Mountain or TileType.Palisade or TileType.Door or TileType.Tree
            or TileType.Campfire or TileType.Forge or TileType.Fountain or TileType.Waystone
            or TileType.TreasureChest or TileType.Crystal or TileType.Monument or TileType.Altar
            or TileType.EnemyBanner or TileType.DungeonPortal;

    public static int DeterministicHash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (x * 374761393) ^ (y * 668265263) ^ (seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) & 0x7FFFFFFF;
        }
    }
}
