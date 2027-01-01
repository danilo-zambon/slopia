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
    DrFetus = 10,
    Ludovico = 11,
    EpicFetus = 12,
    MonstrosLung = 13,
    ChocolateMilk = 14,
    MawOfTheVoid = 15,
    PopEyeball = 16,
    Lachryphagy = 17,
    BoneFracture = 18,
    DeathsTouchScythe = 19,
    FlatStone = 20,
    SoyMilk = 21,
    AlmondMilk = 22
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PoraoCreepKind : byte
{
    None = 0,
    AcidGreen = 1,
    BloodRed = 2,
    HolyLight = 3,
    TarSlow = 4,
    IceFreeze = 5,
    LemonYellow = 6
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PoraoBombSynergy : byte
{
    None = 0,
    SadBombs = 1,
    BrimstoneBombs = 2,
    ScatterBombs = 3,
    HotBombs = 4,
    PoisonBombs = 5,
    BobbyHoming = 6,
    GlitterBombs = 7,
    ButtBombs = 8
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PoraoSpecialRule : byte
{
    None = 0,
    Proptosis = 1,
    LumpOfCoal = 2,
    CrownOfLight = 3,
    DeadEye = 4,
    Libra = 5,
    HiveMind = 6,
    GnawedLeaf = 7,
    Pyromaniac = 8,
    HostHat = 9,
    MidasTouch = 10,
    PolyphemusCarryOver = 11,
    ExtraLifeDeadCat = 12,
    ExtraLife1Up = 13,
    ExtraLifeGuppyCollar = 14,
    PolaroidShield = 15,
    NegativeBlast = 16,
    DryBabyBlast = 17,
    CelticCross = 18,
    MawRing = 19,
    AriesRam = 20
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PoraoPeriodicActiveKind : byte
{
    None = 0,
    TammysHead = 1,
    BookOfBelial = 2,
    BookOfShadows = 3,
    MegaBlast = 4,
    MegaMush = 5,
    CrackTheSky = 6,
    GuppysHead = 7,
    BoxOfSpiders = 8,
    YumHeart = 9,
    BookOfRevelations = 10,
    ShoopDaWhoop = 11,
    Necronomicon = 12,
    LemonMishap = 13,
    BobRottenHead = 14,
    MonstrosTooth = 15,
    GlassCannon = 16,
    FartCloud = 17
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
    PoraoFamiliarKind FamiliarKind = PoraoFamiliarKind.None,
    double ShotSpeedMultiplier = 1.0,
    bool Spectral = false,
    bool Boomerang = false,
    bool TechZeroLinks = false,
    PoraoCreepKind CreepKind = PoraoCreepKind.None,
    PoraoBombSynergy BombSynergy = PoraoBombSynergy.None,
    PoraoSpecialRule SpecialRule = PoraoSpecialRule.None,
    PoraoPeriodicActiveKind PeriodicActive = PoraoPeriodicActiveKind.None,
    int OrbitalContactDamage = 0);

public sealed record PoraoRelicSlotEntry(string RelicId, int GlitchSeed = 0);
