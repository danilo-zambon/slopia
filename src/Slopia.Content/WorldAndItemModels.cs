using System.Text.Json.Serialization;
using Slopia.Contracts;

namespace Slopia.Content;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ZonePvpRule : byte
{
    SafeTown = 0,
    OpenPve = 1,
    OpenPvpFrontier = 2
}

/// <summary>
/// Template declarativo de item/equipamento/consumível (renderizado no cliente via SpriteItemId de PixelArt/ e otsp).
/// </summary>
public sealed record ItemTemplateDefinition(
    string Id,
    string NameKey,
    string DescriptionKey,
    EquipmentSlotKind Slot,
    bool IsTwoHanded,
    bool ProtectsDropsOnDeath,
    PowerGrade Grade,
    int RequiredLevel,
    int BaseGoldValue,
    ushort SpriteItemId,
    int BonusAttack,
    int BonusDefense,
    int BonusMaxHp,
    int RestoreHpAmount,
    string? GrantedSkillId,
    int WeightOz = 20,
    int RestoreResourceAmount = 0,
    int BonusAgility = 0,
    ItemUsageTargetKind UsageTarget = ItemUsageTargetKind.None,
    int RuneRangeSqm = 0,
    string DefenseMaterialTag = "metal_plate",
    ItemRarity Rarity = ItemRarity.Common,
    IReadOnlyList<string>? ItemSkillPoolIds = null,
    bool BossExclusive = false,
    IReadOnlyList<string>? SynergyTags = null);

/// <summary>
/// Regra declarativa de sorteio de skills por raridade de item:
/// Comum/Incomum: 0..0 (nenhum) | Raro: 0..1 (moderado) | Épico: 1..2 (alto) | Lendário: 1..3 (muito alto).
/// </summary>
public sealed record ItemRaritySkillRule(
    ItemRarity Rarity,
    string NameKey,
    string PowerTierLabelKey,
    int MinRolledSkills,
    int MaxRolledSkills,
    double MinPowerIndex,
    double MaxPowerIndex);

/// <summary>
/// Sinergia declarativa por Grau de Item equipado (Grau 4 até Grau Especial).
/// Itens de Grau Especial são raros e ligados a Bosses/Raids.
/// </summary>
public sealed record ItemGradeSynergyRule(
    PowerGrade Grade,
    string NameKey,
    int MinEquippedPiecesForBonus,
    double AttackMultiplierBonus,
    double DefenseMultiplierBonus,
    double SkillPotencyBonus,
    double CooldownReductionRatio,
    bool RequiresBossOrigin);

/// <summary>
/// Catálogo declarativo das regras de skills exclusivas de item, sorteio por raridade e sinergias por grau.
/// </summary>
public sealed record ItemSkillRulesDefinition(
    bool UnlimitedSimultaneousActiveItemSkills = true,
    IReadOnlyList<ItemRaritySkillRule>? RarityRules = null,
    IReadOnlyList<ItemGradeSynergyRule>? GradeSynergies = null);

/// <summary>
/// Configuração declarativa de PvP e Marcação de Agressor (atrás de feature flag).
/// </summary>
public sealed record PvpRulesDefinition(
    bool Enabled = true,
    int AggressorMarkDurationMs = 60000,
    int SerialAggressorKillThreshold = 3,
    int SerialAggressorDurationMs = 300000,
    bool BlockProtectionZoneWhileMarked = true,
    bool PvpNormalizationEnabled = true,
    double PvpDamageMultiplier = 0.72,
    double PvpHealMultiplier = 0.80,
    double PvpShieldMultiplier = 0.85,
    double PvpCritDamageCapMultiplier = 1.65,
    double PvpGradeGapCompressionRatio = 0.30,
    double PvpItemSynergyMultiplier = 0.65);

/// <summary>
/// Zona declarativa de Hunt / Fronteira PvP em qualquer andar vertical Z = -3..+2.
/// </summary>
public sealed record HuntZoneDefinition(
    string Id,
    string NameKey,
    TileCoord Center,
    int RadiusSqm,
    ZonePvpRule PvpRule,
    IReadOnlyList<string> MonsterTemplateIds,
    int TargetPopulation,
    int LeashRadiusSqm);

/// <summary>
/// As 5 emoções dominantes que definem monstros, clima tático e afixos de cada região do mundo.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RegionEmotionKind : byte
{
    Fear = 0,       // Medo
    Resentment = 1, // Ressentimento
    Regret = 2,     // Arrependimento
    Despair = 3,    // Desespero
    Desire = 4      // Desejo
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum NpcRoleKind : byte
{
    TempleHealer = 0,
    DepotKeeper = 1,
    Merchant = 2,
    FrontierGuide = 3
}

public sealed record RegionEmotionAffixSpec(
    string AffixId,
    double MonsterHpMultiplier,
    double MonsterAttackMultiplier,
    double MonsterSpeedMultiplier,
    double LootBonusMultiplier,
    string AmbientTintHex);

public sealed record RegionEmotionDefinition(
    RegionEmotionKind Emotion,
    string NameKey,
    string DescriptionKey,
    TerrainTileKind PrimaryBiomeTerrain,
    IReadOnlyList<string> MonsterTemplateIds,
    RegionEmotionAffixSpec Affix);

public sealed record NpcDefinition(
    string Id,
    string NameKey,
    NpcRoleKind Role,
    ushort SpriteOutfitId,
    string GreetingKey);

public sealed record DungeonKeyDoorSpec(
    string DoorId,
    TileCoord Position,
    string RequiredKeyItemId);

public sealed record DungeonPuzzleSpec(
    string PuzzleId,
    IReadOnlyList<TileCoord> SwitchTiles,
    TileCoord GateTile,
    bool RequireSimultaneous);

public sealed record OpenWorldDungeonDefinition(
    string Id,
    string NameKey,
    RegionEmotionKind Emotion,
    TileCoord SurfaceEntrance,
    int FloorCount,
    int MinLevel,
    string BossTemplateId,
    IReadOnlyList<DungeonKeyDoorSpec> KeyDoors,
    IReadOnlyList<DungeonPuzzleSpec> Puzzles);

public sealed record RaidPhaseSpec(
    int PhaseNumber,
    string BossTemplateId,
    double TriggerHpPercent,
    IReadOnlyList<string> AddMonsterTemplateIds,
    int AddCount);

public sealed record InstancedRaidDefinition(
    string Id,
    string NameKey,
    RegionEmotionKind Emotion,
    TileCoord PortalPosition,
    int RequiredLevel,
    int MinPartySize,
    int MaxPartySize,
    string? RequiredKeyItemId,
    int LockoutMinutes,
    IReadOnlyList<RaidPhaseSpec> Phases,
    IReadOnlyList<string> RewardItemTemplateIds,
    int RewardGold);

public sealed record WorldGenerationConfig(
    ulong DefaultSeed = 0x510B1A2026UL,
    int HalfExtentSqm = 48,
    int CityCount = 3,
    int HuntZoneCount = 8,
    int OpenWorldDungeonCount = 3,
    int RaidPortalCount = 2);
