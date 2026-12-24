using System.Text.Json.Serialization;
using Slopia.Contracts;

namespace Slopia.Content;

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
    string? GrantedSkillId);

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
