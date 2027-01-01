using System.Text.Json.Serialization;

namespace Slopia.Content;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PoraoTearModeOverride : byte
{
    None = 0,
    Brimstone = 1,
    TechX = 2,
    Ipecac = 3,
    MomsKnife = 4,
    CSection = 5,
    Technology = 6,
    SpiritSword = 7,
    Revelation = 8,
    HaemoBurst = 9,
    DrFetus = 10
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PoraoFamiliarKind : byte
{
    None = 0,
    Incubus = 1,
    TwistedPair = 2,
    PsyFly = 3,
    OrbitalShield = 4,
    FollowerShooter = 5,
    BrimstoneBuddy = 6,
    CompanionHelper = 7
}

public sealed record PoraoRelicDefinition(
    string Id,
    string SpriteFile,
    string NameKey,
    string DescriptionKey,
    int Quality,
    IReadOnlyList<string> Tags,
    string TearColorHex = "#60C8FF",
    int DamageFlat = 0,
    double DamageMultiplier = 1.0,
    double FireRateMultiplier = 1.0,
    int ExtraProjectiles = 0,
    int RangeBonusSqm = 0,
    double TearSizeMultiplier = 1.0,
    PoraoTearModeOverride TearModeOverride = PoraoTearModeOverride.None,
    bool Homing = false,
    bool Piercing = false,
    bool Bouncing = false,
    int SplitCount = 0,
    int ExplosiveRadiusSqm = 0,
    bool ChainLightning = false,
    bool GodheadAura = false,
    bool OrbitalTears = false,
    double HolyLightChance = 0.0,
    bool FreezeOnHit = false,
    bool PoisonOnHit = false,
    bool BurnOnHit = false,
    bool FearOnHit = false,
    double LifestealBonus = 0.0,
    int MaxHpBonus = 0,
    double SpeedBonus = 0.0,
    double LuckBonus = 0.0,
    double CritChanceBonus = 0.0,
    double DamageReductionRatio = 0.0,
    bool GrantsHolyMantle = false,
    bool GrantsBlueFliesOnHit = false,
    bool GrantsSpidersOnHit = false,
    bool BlocksEnemyProjectiles = false,
    bool IsTmTrainer = false,
    bool IsCSection = false,
    bool IsRockBottom = false,
    bool IsSacredOrb = false,
    bool IsGlitchedCrown = false,
    PoraoFamiliarKind FamiliarKind = PoraoFamiliarKind.None);

public sealed record PoraoRelicSlotEntry(string RelicId, int GlitchSeed = 0);
