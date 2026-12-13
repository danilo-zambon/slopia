using System.Text.Json;
using System.Text.Json.Serialization;
using Slopia.Core.Sprites;

namespace Slopia.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChatChannel : byte
{
    Global = 0,
    Local = 1,
    Party = 2,
    Whisper = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PvpMode : byte
{
    None = 0,
    ConsensualDuel = 1,
    OpenWorldPvp = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TradeState : byte
{
    Open = 0,
    BothLocked = 1,
    Completed = 2,
    Cancelled = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum NpcRole : byte
{
    Merchant = 0,
    Blacksmith = 1,
    GuardCaptain = 2,
    QuestGuide = 3,
    DistressedTraveler = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorldEventType : byte
{
    None = 0,
    TownInvasion = 1,
    MeteorFall = 2,
    NpcInDistress = 3
}

public sealed record PartyMemberDto(
    string PlayerId,
    string Name,
    int Level,
    int Hp,
    int MaxHp,
    int Mp,
    int MaxMp,
    string? InBattleId,
    ZoneType ZoneType);

public sealed record PartyStateDto(
    string PartyId,
    string LeaderId,
    List<PartyMemberDto> Members);

public sealed record PartyInviteDto(
    string PartyId,
    string FromPlayerId,
    string FromPlayerName);

public sealed record TradeSessionDto(
    string TradeId,
    string PartnerId,
    string PartnerName,
    List<ItemInstance> SelfOfferItems,
    int SelfOfferGold,
    bool SelfLocked,
    bool SelfConfirmed,
    List<ItemInstance> PartnerOfferItems,
    int PartnerOfferGold,
    bool PartnerLocked,
    bool PartnerConfirmed,
    TradeState State);

public sealed record CorpseSummaryDto(
    string CorpseId,
    string OwnerName,
    int X,
    int Y,
    int Gold,
    int ItemCount,
    string? PriorityKillerId,
    int PriorityRemainingSeconds,
    int RemainingSeconds,
    int Z = 0);

public sealed record NpcSummaryDto(
    string Id,
    string Name,
    NpcRole Role,
    string RoleLabel,
    char Glyph,
    string ColorHex,
    int X,
    int Y,
    bool IsHostile,
    string? InBattleId,
    bool HasQuestAvailable,
    int Z = 0,
    GameSpriteBlueprint? Sprite = null);

public sealed record ShopOfferDto(
    string TemplateId,
    string Name,
    string Description,
    EquipmentSlot Slot,
    ItemRarity Rarity,
    int RequiredLevel,
    int BasePrice,
    int BuyPrice,
    int Stock,
    int TargetStock,
    bool IsConsumable,
    bool IsProtectionAmulet);

public sealed record NpcQuestDto(
    string QuestId,
    string Title,
    string Description,
    int Progress,
    int Goal,
    int RewardGold,
    int RewardXp,
    int RewardReputation,
    bool IsAccepted,
    bool IsCompleted);

public sealed record NpcDialogStateDto(
    string NpcId,
    string NpcName,
    string RoleLabel,
    int Reputation,
    string ReputationLabel,
    string LastReply,
    string LastAction,
    bool GeneratedByLlm,
    bool ServiceRefused,
    bool HasHaggleDiscount,
    string PriceModifierSummary,
    List<string> AllowedActions,
    List<ShopOfferDto> ShopOffers,
    NpcQuestDto? Quest);

public sealed record WorldEventSummaryDto(
    string EventId,
    WorldEventType Type,
    string Title,
    string Description,
    int CenterX,
    int CenterY,
    int RemainingSeconds,
    int Progress,
    int Goal,
    string EconomyImpactSummary);

/// <summary>
/// Configuração data-driven de PvP Aberto (estilo Tibia) carregada de data/balance/pvp.json.
/// </summary>
public sealed class PvpBalanceConfig
{
    public int CombatLockSeconds { get; init; } = 30;
    public double InventoryDropFraction { get; init; } = 0.50;
    public double GoldDropFraction { get; init; } = 0.30;
    public double EquippedSlotDropChance { get; init; } = 0.10;
    public int CorpseLifetimeSeconds { get; init; } = 180;
    public int KillerLootPrioritySeconds { get; init; } = 15;

    public int CombatLockTicks => CombatLockSeconds * StatsCalculator.BaseTickRateHz;

    public static PvpBalanceConfig LoadDefault()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "arquivos", "data", "balance", "pvp.json"),
            Path.Combine(AppContext.BaseDirectory, "data", "balance", "pvp.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "arquivos", "data", "balance", "pvp.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "data", "balance", "pvp.json"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "balance", "pvp.json"))
        };

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                try
                {
                    var cfg = JsonSerializer.Deserialize<PvpBalanceConfig>(File.ReadAllText(path), options);
                    if (cfg is not null)
                        return cfg;
                }
                catch
                {
                    // fallback para valores seguros padrão
                }
            }
        }

        return new PvpBalanceConfig();
    }
}
