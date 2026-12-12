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
    AshGround = 25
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

public readonly record struct GridPos(int X, int Y)
{
    public int ManhattanDistance(GridPos other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y);
}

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
    bool IsDisconnectedCombatLocked = false);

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
    bool IsChestGuard = false);

public sealed record BattleMarkerDto(
    string BattleId,
    int X,
    int Y,
    int AllyCount,
    int EnemyCount,
    bool IsPvp);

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
        _ => TileType.Grass
    };

    public static bool IsWalkable(TileType tile) =>
        tile is not (TileType.Tree or TileType.Water or TileType.StoneWall or TileType.Mountain or TileType.Lava or TileType.Crystal);
}
