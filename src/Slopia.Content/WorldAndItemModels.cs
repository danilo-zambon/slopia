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
    string DefenseMaterialTag = "metal_plate");

/// <summary>
/// Configuração declarativa de PvP e Marcação de Agressor (atrás de feature flag).
/// </summary>
public sealed record PvpRulesDefinition(
    bool Enabled = true,
    int AggressorMarkDurationMs = 60000,
    int SerialAggressorKillThreshold = 3,
    int SerialAggressorDurationMs = 300000,
    bool BlockProtectionZoneWhileMarked = true);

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
