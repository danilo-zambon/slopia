using System.Text.Json.Serialization;
using Slopia.Core.Sprites;

namespace Slopia.Core.Models;

public enum TileType : byte
{
    Grass = 0,
    Tree = 1,
    Water = 2,
    StoneWall = 3,
    Road = 4,
    TownFloor = 5,
    PvpGround = 6,
    DungeonPortal = 7,
    Swamp = 8,
    Sand = 9,
    Mountain = 10,
    DungeonFloor = 11,
    TreasureChest = 12,
    TrapTile = 13,
    Snow = 14,
    Lava = 15,
    RuinsFloor = 16,
    AbyssGround = 17,
    Crystal = 18,
    Bridge = 19,
    CherryGround = 20,
    MushroomFloor = 21,
    SavannaGrass = 22,
    GraveyardSoil = 23,
    JungleFloor = 24,
    AshGround = 25,
    StairsUp = 26,
    StairsDown = 27,
    Waystone = 28,
    DeepWater = 29,
    WoodWall = 30,
    HouseFloor = 31,
    Fountain = 32,
    Campfire = 33,
    Monument = 34,
    Palisade = 35,
    EnemyBanner = 36,
    CaveFloor = 37,
    CaveWall = 38,
    Cliff = 39,
    Altar = 40,
    FlowerBed = 41,
    Door = 42,
    MineRail = 43,
    Dock = 44,
    VoidAir = 45,
    Forge = 46
}

public enum BiomeType : byte
{
    Town = 0,
    Plains = 1,
    Forest = 2,
    Swamp = 3,
    Desert = 4,
    PvpFrontier = 5,
    Tundra = 6,
    Volcano = 7,
    ArcaneRuins = 8,
    CorruptedAbyss = 9,
    CherryBlossom = 10,
    MushroomGrove = 11,
    CrystalCavern = 12,
    Savanna = 13,
    CursedGraveyard = 14,
    FrozenPeaks = 15,
    Jungle = 16,
    Ashlands = 17
}

public enum ZoneType : byte
{
    SafeTown = 0,
    WildPve = 1,
    OpenPvp = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WaystoneKind : byte
{
    City = 0,
    Dungeon = 1,
    Raid = 2,
    Landmark = 3
}

public readonly record struct GridPos(int X, int Y)
{
    public int ManhattanDistance(GridPos other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y);
}

public readonly record struct GridPos3D(int X, int Y, int Z)
{
    public int ManhattanDistance2D(GridPos3D other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y);
    public GridPos To2D() => new(X, Y);
}

public sealed record WaystoneDto(
    string Id,
    string Name,
    WaystoneKind Kind,
    int X,
    int Y,
    int Z,
    string RegionLabel,
    int RecommendedLevel,
    bool IsDiscovered);

public sealed record DeathStateDto(
    string CauseOfDeath,
    string KillerName,
    bool IsPvpDeath,
    int DeathX,
    int DeathY,
    int DeathZ,
    string DeathRegionName,
    int XpLost,
    int GoldLost,
    int ItemsDroppedCount,
    bool AmuletSavedEquipment,
    string RespawnDestinationName,
    List<WaystoneDto> RespawnOptions);

public sealed record EnemyVillageSummaryDto(
    string Id,
    string Name,
    int CenterX,
    int CenterY,
    int Stage,
    int MaxStage,
    int ActiveDefenders,
    bool ChieftainAlive);

public sealed record PlayerSummaryDto(
    string Id,
    string Name,
    int X,
    int Y,
    int Level,
    int Hp,
    int MaxHp,
    int Mp,
    int MaxMp,
    string? InBattleId,
    bool IsAlive,
    string BirthClassName = "",
    string SpecializedClassName = "",
    int Gold = 0,
    int CombatLockSeconds = 0,
    string? PartyId = null,
    bool IsDisconnectedCombatLocked = false,
    int Z = 0,
    HeroVisualSignatureDto? VisualSignature = null,
    string? GuildTag = null);

public sealed record MonsterSummaryDto(
    string Id,
    string Name,
    char Glyph,
    string ColorHex,
    int X,
    int Y,
    int Level,
    int Hp,
    int MaxHp,
    string? InBattleId,
    bool IsAggressive = true,
    bool IsChestGuard = false,
    int Z = 0,
    int TileFootprint = 1,
    GameSpriteBlueprint? Sprite = null,
    int TileFootprintW = 0,
    int TileFootprintH = 0)
{
    public int EffectiveFootprintW => Math.Clamp(TileFootprintW > 0 ? TileFootprintW : TileFootprint, 1, 3);
    public int EffectiveFootprintH => Math.Clamp(TileFootprintH > 0 ? TileFootprintH : TileFootprint, 1, 3);
    public bool IsMultiTile => EffectiveFootprintW > 1 || EffectiveFootprintH > 1;
}

/// <summary>
/// Geometria determinística de criaturas multi-tile (1×1, 2×1, 1×2, 2×2, 3×2, 2×3, 3×3 — máximo 3×3).
/// Compartilhada entre servidor (colisão/interação/IA) e cliente (renderização/mouse/labels).
/// </summary>
public static class WorldMonsterFootprint
{
    public static (int MinX, int MinY, int MaxX, int MaxY) GetBounds(int x, int y, int footprint) =>
        GetBounds(x, y, footprint, footprint);

    public static (int MinX, int MinY, int MaxX, int MaxY) GetBounds(int x, int y, int footprintW, int footprintH)
    {
        var w = Math.Clamp(footprintW, 1, 3);
        var h = Math.Clamp(footprintH, 1, 3);
        var (minX, maxX) = w switch
        {
            1 => (x, x),
            2 => (x - 1, x),
            _ => (x - 1, x + 1)
        };
        var (minY, maxY) = h switch
        {
            1 => (y, y),
            2 => (y - 1, y),
            _ => (y - 1, y + 1)
        };
        return (minX, minY, maxX, maxY);
    }

    public static bool ContainsTile(int monsterX, int monsterY, int footprint, int tileX, int tileY) =>
        ContainsTile(monsterX, monsterY, footprint, footprint, tileX, tileY);

    public static bool ContainsTile(int monsterX, int monsterY, int footprintW, int footprintH, int tileX, int tileY)
    {
        var (minX, minY, maxX, maxY) = GetBounds(monsterX, monsterY, footprintW, footprintH);
        return tileX >= minX && tileX <= maxX && tileY >= minY && tileY <= maxY;
    }

    public static int DistanceToTile(int monsterX, int monsterY, int footprint, int tileX, int tileY) =>
        DistanceToTile(monsterX, monsterY, footprint, footprint, tileX, tileY);

    public static int DistanceToTile(int monsterX, int monsterY, int footprintW, int footprintH, int tileX, int tileY)
    {
        var (minX, minY, maxX, maxY) = GetBounds(monsterX, monsterY, footprintW, footprintH);
        var dx = tileX < minX ? minX - tileX : (tileX > maxX ? tileX - maxX : 0);
        var dy = tileY < minY ? minY - tileY : (tileY > maxY ? tileY - maxY : 0);
        return dx + dy;
    }
}

public sealed record BattleMarkerDto(
    string BattleId,
    int X,
    int Y,
    int AllyCount,
    int EnemyCount,
    bool IsPvp,
    int Z = 0);

public static class TileGlyphs
{
    public static char ToChar(TileType tile) => tile switch
    {
        TileType.Grass => '.',
        TileType.Tree => 'T',
        TileType.Water => '~',
        TileType.StoneWall => '#',
        TileType.Road => ':',
        TileType.TownFloor => '_',
        TileType.PvpGround => ',',
        TileType.DungeonPortal => 'O',
        TileType.Swamp => ';',
        TileType.Sand => '"',
        TileType.Mountain => '^',
        TileType.DungeonFloor => '=',
        TileType.TreasureChest => '$',
        TileType.TrapTile => '!',
        TileType.Snow => '*',
        TileType.Lava => 'L',
        TileType.RuinsFloor => '+',
        TileType.AbyssGround => '%',
        TileType.Crystal => 'C',
        TileType.Bridge => 'B',
        TileType.CherryGround => 'p',
        TileType.MushroomFloor => 'm',
        TileType.SavannaGrass => 'v',
        TileType.GraveyardSoil => 'g',
        TileType.JungleFloor => 'j',
        TileType.AshGround => 'a',
        TileType.StairsUp => '<',
        TileType.StairsDown => '>',
        TileType.Waystone => 'W',
        TileType.DeepWater => 'w',
        TileType.WoodWall => 'H',
        TileType.HouseFloor => 'h',
        TileType.Fountain => 'F',
        TileType.Campfire => 'f',
        TileType.Monument => 'K',
        TileType.Palisade => 'P',
        TileType.EnemyBanner => 'b',
        TileType.CaveFloor => 'c',
        TileType.CaveWall => 'X',
        TileType.Cliff => 'M',
        TileType.Altar => 'A',
        TileType.FlowerBed => 'y',
        TileType.Door => 'D',
        TileType.MineRail => 'r',
        TileType.Dock => 'd',
        TileType.VoidAir => ' ',
        TileType.Forge => 'G',
        _ => '.'
    };

    public static TileType FromChar(char c) => c switch
    {
        '.' => TileType.Grass,
        'T' => TileType.Tree,
        '~' => TileType.Water,
        '#' => TileType.StoneWall,
        ':' => TileType.Road,
        '_' => TileType.TownFloor,
        ',' => TileType.PvpGround,
        'O' => TileType.DungeonPortal,
        ';' => TileType.Swamp,
        '"' => TileType.Sand,
        '^' => TileType.Mountain,
        '=' => TileType.DungeonFloor,
        '$' => TileType.TreasureChest,
        '!' => TileType.TrapTile,
        '*' => TileType.Snow,
        'L' => TileType.Lava,
        '+' => TileType.RuinsFloor,
        '%' => TileType.AbyssGround,
        'C' => TileType.Crystal,
        'B' => TileType.Bridge,
        'p' => TileType.CherryGround,
        'm' => TileType.MushroomFloor,
        'v' => TileType.SavannaGrass,
        'g' => TileType.GraveyardSoil,
        'j' => TileType.JungleFloor,
        'a' => TileType.AshGround,
        '<' => TileType.StairsUp,
        '>' => TileType.StairsDown,
        'W' => TileType.Waystone,
        'w' => TileType.DeepWater,
        'H' => TileType.WoodWall,
        'h' => TileType.HouseFloor,
        'F' => TileType.Fountain,
        'f' => TileType.Campfire,
        'K' => TileType.Monument,
        'P' => TileType.Palisade,
        'b' => TileType.EnemyBanner,
        'c' => TileType.CaveFloor,
        'X' => TileType.CaveWall,
        'M' => TileType.Cliff,
        'A' => TileType.Altar,
        'y' => TileType.FlowerBed,
        'D' => TileType.Door,
        'r' => TileType.MineRail,
        'd' => TileType.Dock,
        ' ' => TileType.VoidAir,
        'G' => TileType.Forge,
        _ => TileType.Grass
    };

    public static bool IsWalkable(TileType tile) =>
        tile is not (
            TileType.Tree or
            TileType.Water or
            TileType.DeepWater or
            TileType.StoneWall or
            TileType.WoodWall or
            TileType.Palisade or
            TileType.CaveWall or
            TileType.Cliff or
            TileType.Mountain or
            TileType.Lava or
            TileType.Crystal or
            TileType.Waystone or
            TileType.Fountain or
            TileType.Campfire or
            TileType.Monument or
            TileType.Altar or
            TileType.Forge or
            TileType.VoidAir);

    public static string FormatFloorLabel(int z) => z switch
    {
        0 => "Superficie (Z:0)",
        > 0 => $"+{z} Andar (Z:+{z})",
        < 0 => $"{Math.Abs(z)}o Subsolo (Z:{z})"
    };
}
