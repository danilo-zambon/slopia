using System.Text.Json.Serialization;

namespace Slopia.Content;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ArchonCreatureAbilityKind : byte
{
    AbyssalTsunamiWhirlpool = 1,
    SolarLineBreath = 2,
    ObsidianMagmaQuake = 3,
    PhoenixRebirthHealNova = 4,
    VoidTripleBreath = 5,
    CelestialSpearRain = 6,
    SeismicMapCharge = 7,
    HydraNineElementBreath = 8,
    FenrirStarDevour = 9,
    KrakenRiftTentacles = 10,
    RunicCannonAndBarrier = 11,
    CrimsonDimensionalSlash = 12,
    SpectralReaperExecute = 13,
    RaijuLightningBlitz = 14,
    InfernalHellPortals = 15,
    BasiliskPetrifyGaze = 16,
    CosmicBlackHoleSupernova = 17,
    PrimevalRootsDrain = 18,
    SandstormArmorMeltVenom = 19,
    TitanicAxeTerrainShatter = 20,
    GlacialScreenFreeze = 21,
    EclipseShadowStrike = 22,
    PrimordialSwarmConsume = 23,
    EndlessFlameCavalry = 24,
    ContinentTurtleShieldCrush = 25
}

/// <summary>
/// Definição declarativa de cada uma das 25 criaturas colossais invocáveis pelos "Portões da Criação"
/// do Arconte da Origem (data/balance/archon_creation_creatures.json).
/// </summary>
public sealed record ArchonCreationCreatureDefinition(
    int Index,
    string Id,
    string NameKey,
    string AppearanceKey,
    string AbilityKey,
    ArchonCreatureAbilityKind AbilityKind,
    ushort OutfitId,
    string PrimaryColorHex,
    string SecondaryColorHex,
    string VfxAssetId,
    DamageElement AttackElement,
    int AbilityRadiusSqm = 4,
    int AbilityCooldownMs = 2500);
