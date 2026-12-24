using System.Text.Json.Serialization;

namespace Slopia.Contracts;

/// <summary>
/// Coordenada discreta 3D estilo Tibia (sqm X, Y e andar vertical Z = -3..+2).
/// </summary>
public readonly record struct TileCoord(int X, int Y, sbyte Z)
{
    public int ChebyshevDistance2D(TileCoord other) =>
        (int)Math.Min(int.MaxValue, Math.Max(Math.Abs((long)X - other.X), Math.Abs((long)Y - other.Y)));

    public bool IsSameFloor(TileCoord other) => Z == other.Z;
}

/// <summary>
/// Tipos de terreno base enviados na viewport do mapa (renderizados no cliente a partir de PixelArt/ e otsp).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TerrainTileKind : byte
{
    Grass = 0,
    TownStone = 1,
    Road = 2,
    Sand = 3,
    Water = 4,
    StoneWall = 5,
    WoodFloor = 6,
    DungeonFloor = 7,
    StairsDown = 8,
    StairsUp = 9,
    Lava = 10,
    TreeBlocked = 11
}

/// <summary>
/// 8 direções discretas de movimento e mira no grid 2D.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GridDirection : byte
{
    North = 0,
    East = 1,
    South = 2,
    West = 3,
    NorthEast = 4,
    SouthEast = 5,
    SouthWest = 6,
    NorthWest = 7
}

public static class GridDirectionExtensions
{
    public static (int Dx, int Dy) ToDelta(this GridDirection dir) => dir switch
    {
        GridDirection.North => (0, -1),
        GridDirection.East => (1, 0),
        GridDirection.South => (0, 1),
        GridDirection.West => (-1, 0),
        GridDirection.NorthEast => (1, -1),
        GridDirection.SouthEast => (1, 1),
        GridDirection.SouthWest => (-1, 1),
        GridDirection.NorthWest => (-1, -1),
        _ => (0, 1)
    };

    public static bool IsDiagonal(this GridDirection dir) =>
        dir is GridDirection.NorthEast or GridDirection.SouthEast or GridDirection.SouthWest or GridDirection.NorthWest;

    public static GridDirection ToCardinalFacing(this GridDirection dir, GridDirection fallback = GridDirection.South) => dir switch
    {
        GridDirection.North or GridDirection.East or GridDirection.South or GridDirection.West => dir,
        GridDirection.NorthEast or GridDirection.SouthEast => GridDirection.East,
        GridDirection.NorthWest or GridDirection.SouthWest => GridDirection.West,
        _ => fallback
    };

    public static GridDirection FromVector(int dx, int dy, GridDirection fallback = GridDirection.South)
    {
        if (dx == 0 && dy == 0)
            return fallback;

        if (Math.Abs(dx) >= Math.Abs(dy))
            return dx > 0 ? GridDirection.East : GridDirection.West;

        return dy > 0 ? GridDirection.South : GridDirection.North;
    }
}

/// <summary>
/// Graus de poder e raridade de obtenção (substituindo nivelamento linear por faixas controladas em dados).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PowerGrade : byte
{
    Grade4 = 0,
    Grade3 = 1,
    Grade2 = 2,
    Grade1 = 3,
    SemiSpecial = 4,
    SpecialGrade = 5,
    Anomaly = 6
}

/// <summary>
/// Formas geométricas de seleção de alvo no combate em tempo real estilo Tibia.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SpatialTargetingMode : byte
{
    Self = 0,
    TargetLock = 1,
    DirectionalMask = 2,
    CenteredMask = 3,
    CrosshairTileMask = 4,
    LinearProjectile = 5,
    SpatialDomain = 6,
    GroundTrap = 7
}

/// <summary>
/// Arquétipo procedural exclusivo para efeitos visuais (VFX) de habilidades
/// (renderizado 100% pelo sintetizador próprio, sem usar sprites de efeitos de PixelArt/otsp).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProceduralVfxArchetype : byte
{
    SlashArc = 0,
    PiercingLance = 1,
    EnergyBeam = 2,
    ExpandingWave = 3,
    RunicSeal = 4,
    LightningChain = 5,
    GravityVortex = 6,
    FlameBurst = 7,
    CrystalShards = 8,
    ShadowTendrils = 9,
    AuraPulse = 10,
    DomainBarrier = 11
}

/// <summary>
/// Posturas de luta em tempo real estilo Tibia (ofensivo, equilibrado, defensivo).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FightStance : byte
{
    Balanced = 0,
    Offensive = 1,
    Defensive = 2
}

/// <summary>
/// Modos de perseguição em tempo real estilo Tibia (ficar parado ou perseguir alvo travado).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChaseMode : byte
{
    Stand = 0,
    Chase = 1
}

/// <summary>
/// Slots de equipamento estilo Tibia (9 slots de equipamento + consumível).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EquipmentSlotKind : byte
{
    MainHand = 0,
    OffHand = 1,
    Helmet = 2,
    Armor = 3,
    Pants = 4,
    Boots = 5,
    Ring1 = 6,
    Ring2 = 7,
    Amulet = 8,
    Consumable = 9
}

/// <summary>
/// Forma de mira ao utilizar itens consumíveis, poções e runas.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ItemUsageTargetKind : byte
{
    None = 0,
    Self = 1,
    TargetActor = 2,
    TargetTile = 3
}

/// <summary>
/// Operações em tempo real de gerenciamento de Grupo (Party) com XP compartilhada.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PartyActionKind : byte
{
    Invite = 0,
    Accept = 1,
    Leave = 2
}

/// <summary>
/// Marcação autoritativa de agressor em PvP estilo Tibia (atrás de feature flag).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PvpAggressorMark : byte
{
    None = 0,
    Aggressor = 1,
    SerialAggressor = 2
}

/// <summary>
/// Especificação determinística e compacta do VFX procedural de uma habilidade.
/// </summary>
public sealed record SkillVisualSpec(
    ProceduralVfxArchetype Archetype,
    string PrimaryColorHex,
    string SecondaryColorHex,
    string AccentColorHex,
    int Seed,
    byte FrameCount = 6,
    float Scale = 1.0f);
