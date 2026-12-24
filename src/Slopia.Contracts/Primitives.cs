using System.Text.Json.Serialization;

namespace Slopia.Contracts;

/// <summary>
/// Coordenada discreta 3D estilo Tibia (sqm X, Y e andar vertical Z = -3..+2).
/// </summary>
public readonly record struct TileCoord(int X, int Y, sbyte Z)
{
    public int ChebyshevDistance2D(TileCoord other) =>
        Math.Max(Math.Abs(X - other.X), Math.Abs(Y - other.Y));

    public bool IsSameFloor(TileCoord other) => Z == other.Z;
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
