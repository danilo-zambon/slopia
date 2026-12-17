using System.Text.Json;
using System.Text.Json.Serialization;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.World.ClassWorldMechanics;

namespace Slopia.Core.Protocol;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(LoginIntent), "login")]
[JsonDerivedType(typeof(MoveIntent), "move")]
[JsonDerivedType(typeof(InteractIntent), "interact")]
[JsonDerivedType(typeof(JoinBattleIntent), "join_battle")]
[JsonDerivedType(typeof(BattleActionIntent), "battle_action")]
[JsonDerivedType(typeof(ChatSendIntent), "chat")]
[JsonDerivedType(typeof(AllocateStatIntent), "allocate_stat")]
[JsonDerivedType(typeof(UnlockSkillNodeIntent), "unlock_skill")]
[JsonDerivedType(typeof(EquipItemIntent), "equip_item")]
[JsonDerivedType(typeof(UnequipSlotIntent), "unequip_slot")]
[JsonDerivedType(typeof(IdentifyItemIntent), "identify_item")]
[JsonDerivedType(typeof(PartyIntent), "party")]
[JsonDerivedType(typeof(TradeIntent), "trade")]
[JsonDerivedType(typeof(DuelRequestIntent), "duel_request")]
[JsonDerivedType(typeof(PvpAttackIntent), "pvp_attack")]
[JsonDerivedType(typeof(LootCorpseIntent), "loot_corpse")]
[JsonDerivedType(typeof(NpcChatIntent), "npc_chat")]
[JsonDerivedType(typeof(ShopTransactionIntent), "shop_transaction")]
[JsonDerivedType(typeof(UseItemIntent), "use_item")]
[JsonDerivedType(typeof(EnterDungeonIntent), "enter_dungeon")]
[JsonDerivedType(typeof(LeaveInstanceIntent), "leave_instance")]
[JsonDerivedType(typeof(EnterRaidIntent), "enter_raid")]
[JsonDerivedType(typeof(ToggleEquipSkillIntent), "toggle_equip_skill")]
[JsonDerivedType(typeof(DeleteCharacterIntent), "delete_character")]
[JsonDerivedType(typeof(TeleportWaystoneIntent), "teleport_waystone")]
[JsonDerivedType(typeof(RespawnIntent), "respawn")]
[JsonDerivedType(typeof(UseClassFieldSkillIntent), "use_class_field_skill")]
[JsonDerivedType(typeof(ToggleBindingVowIntent), "toggle_binding_vow")]
[JsonDerivedType(typeof(RespecSkillTreeIntent), "respec_skill_tree")]
[JsonDerivedType(typeof(InspectGrimoireIntent), "inspect_grimoire")]
public abstract record ClientMessage;

public sealed record LoginIntent(string PlayerName, string? SpecializedClassId = null, string? Password = null) : ClientMessage;
public sealed record MoveIntent(int Dx, int Dy) : ClientMessage;
public sealed record InteractIntent() : ClientMessage;
public sealed record JoinBattleIntent(string BattleId) : ClientMessage;
public sealed record BattleActionIntent(string BattleId, BattleActionType Action, string? TargetId, string? SkillId = null, bool ClearQueue = false) : ClientMessage;
public sealed record ChatSendIntent(string Text, ChatChannel Channel = ChatChannel.Global, string? TargetPlayerName = null) : ClientMessage;
public sealed record AllocateStatIntent(StatKind Stat) : ClientMessage;
public sealed record UnlockSkillNodeIntent(string NodeId) : ClientMessage;
public sealed record EquipItemIntent(string ItemId, EquipmentSlot? TargetSlot = null) : ClientMessage;
public sealed record UnequipSlotIntent(EquipmentSlot Slot) : ClientMessage;
public sealed record IdentifyItemIntent(string ItemId) : ClientMessage;
public sealed record PartyIntent(string Action, string? TargetPlayerId = null) : ClientMessage;
public sealed record TradeIntent(string Action, string? TargetPlayerId = null, string? ItemId = null, int Gold = 0) : ClientMessage;
public sealed record DuelRequestIntent(string Action, string TargetPlayerId) : ClientMessage;
public sealed record PvpAttackIntent(string TargetPlayerId) : ClientMessage;
public sealed record LootCorpseIntent(string CorpseId) : ClientMessage;
public sealed record NpcChatIntent(string NpcId, string Message) : ClientMessage;
public sealed record ShopTransactionIntent(string NpcId, string Action, string ItemId = "", int Quantity = 1) : ClientMessage;
public sealed record UseItemIntent(string ItemId) : ClientMessage;
public sealed record EnterDungeonIntent(int LevelBracket = 1, bool AsParty = true) : ClientMessage;
public sealed record LeaveInstanceIntent() : ClientMessage;
public sealed record EnterRaidIntent(string RaidId) : ClientMessage;
public sealed record ToggleEquipSkillIntent(string SkillId) : ClientMessage;
public sealed record DeleteCharacterIntent(string ConfirmationText) : ClientMessage;
public sealed record TeleportWaystoneIntent(string WaystoneId) : ClientMessage;
public sealed record RespawnIntent(string? WaystoneId = null) : ClientMessage;
public sealed record UseClassFieldSkillIntent(int SlotIndex, int DirX = 0, int DirY = 0) : ClientMessage;
public sealed record ToggleBindingVowIntent(BuildBindingVowId VowId, bool Enable) : ClientMessage;
public sealed record RespecSkillTreeIntent(string NpcId) : ClientMessage;
public sealed record InspectGrimoireIntent(string TargetPlayerId) : ClientMessage;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(WelcomeMessage), "welcome")]
[JsonDerivedType(typeof(WorldSnapshotMessage), "world_snapshot")]
[JsonDerivedType(typeof(CharacterSheetMessage), "character_sheet")]
[JsonDerivedType(typeof(BattleStateMessage), "battle_state")]
[JsonDerivedType(typeof(BattleEndedMessage), "battle_ended")]
[JsonDerivedType(typeof(LogMessage), "log")]
[JsonDerivedType(typeof(ErrorMessage), "error")]
[JsonDerivedType(typeof(PartyUpdateMessage), "party_update")]
[JsonDerivedType(typeof(TradeUpdateMessage), "trade_update")]
[JsonDerivedType(typeof(DuelInviteMessage), "duel_invite")]
[JsonDerivedType(typeof(NpcDialogMessage), "npc_dialog")]
[JsonDerivedType(typeof(WorldEventBannerMessage), "world_event_banner")]
[JsonDerivedType(typeof(InstanceStateMessage), "instance_state")]
[JsonDerivedType(typeof(CharacterDeletedMessage), "character_deleted")]
[JsonDerivedType(typeof(PlayerDiedMessage), "player_died")]
[JsonDerivedType(typeof(WaystonesStateMessage), "waystones_state")]
[JsonDerivedType(typeof(SpeechBubbleMessage), "speech_bubble")]
[JsonDerivedType(typeof(FieldEffectEventMessage), "field_effect_event")]
[JsonDerivedType(typeof(AwakeningProgressMessage), "awakening_progress")]
[JsonDerivedType(typeof(GrimoireInspectMessage), "grimoire_inspect")]
public abstract record ServerMessage;

public sealed record WelcomeMessage(
    string PlayerId,
    string PlayerName,
    string ZoneName,
    int MapWidth,
    int MapHeight,
    string[] TileRows,
    int TickRateHz) : ServerMessage;

public sealed record WorldSnapshotMessage(
    long Tick,
    string ZoneName,
    ZoneType CurrentZoneType,
    BiomeType CurrentBiome,
    PlayerSummaryDto Self,
    PrimaryStats SelfStats,
    int Xp,
    int XpToNextLevel,
    int UnspentStatPoints,
    int UnspentSkillPoints,
    List<PlayerSummaryDto> Players,
    List<MonsterSummaryDto> Monsters,
    List<BattleMarkerDto> Battles,
    int Gold = 0,
    int CombatLockSeconds = 0,
    List<NpcSummaryDto>? Npcs = null,
    List<CorpseSummaryDto>? Corpses = null,
    WorldEventSummaryDto? ActiveEvent = null,
    InstanceSummaryDto? CurrentInstance = null,
    int ViewportOriginX = 0,
    int ViewportOriginY = 0,
    string[]? ViewportTileRows = null,
    int CurrentZ = 0,
    List<WaystoneDto>? DiscoveredWaystones = null,
    bool NearWaystone = false,
    string? NearbyStructureName = null,
    DeathStateDto? PendingDeath = null,
    string[]? ViewportBiomeRows = null,
    List<RadarPingDto>? RadarPings = null,
    bool IsStealthed = false,
    int FieldSlot0CooldownSec = 0,
    int FieldSlot1CooldownSec = 0,
    string? FieldSlot0Label = null,
    string? FieldSlot1Label = null,
    bool ClearSubsoilVignette = false) : ServerMessage;

public sealed record CharacterSheetMessage(
    string PlayerId,
    string Name,
    int Level,
    int Xp,
    int XpToNextLevel,
    int UnspentStatPoints,
    int UnspentSkillPoints,
    string BirthClassId,
    string BirthClassName,
    string SpecializedClassId,
    string SpecializedClassName,
    bool IsPureblood,
    PrimaryStats BaseStats,
    PrimaryStats TotalStats,
    DerivedStats Derived,
    Dictionary<EquipmentSlot, ItemInstance> Equipped,
    List<ItemInstance> Inventory,
    List<SkillTreeNode> AvailableTreeNodes,
    List<string> UnlockedNodeIds,
    int Gold = 0,
    Dictionary<string, int>? SkillNodeRanks = null,
    List<string>? EquippedActiveSkillIds = null,
    List<CapturedCompanion>? CapturedCompanions = null,
    CharacterInnateMechanic? Individuality = null,
    List<BuildBindingVowId>? ActiveBuildVows = null,
    int RespecCount = 0,
    int NextRespecGoldCost = 200) : ServerMessage;

public sealed record BattleStateMessage(BattleSnapshotDto Battle) : ServerMessage;

public sealed record BattleEndedMessage(
    string BattleId,
    BattleOutcome Outcome,
    string Summary) : ServerMessage;

public sealed record LogMessage(string Category, string Text) : ServerMessage;

public sealed record ErrorMessage(string Text) : ServerMessage;

public sealed record PartyUpdateMessage(
    PartyStateDto? Party,
    PartyInviteDto? PendingInvite = null) : ServerMessage;

public sealed record TradeUpdateMessage(
    TradeSessionDto? Trade,
    string? PendingFromPlayerId = null,
    string? PendingFromPlayerName = null) : ServerMessage;

public sealed record DuelInviteMessage(
    string FromPlayerId,
    string FromPlayerName) : ServerMessage;

public sealed record NpcDialogMessage(NpcDialogStateDto Dialog) : ServerMessage;

public sealed record WorldEventBannerMessage(
    WorldEventSummaryDto? ActiveEvent,
    string BannerText) : ServerMessage;

public sealed record InstanceStateMessage(
    InstanceSummaryDto? Instance,
    int MapWidth,
    int MapHeight,
    string[]? TileRows,
    List<RaidProgressDto>? RaidProgress = null) : ServerMessage;

public sealed record CharacterDeletedMessage(
    string PlayerName,
    string Message) : ServerMessage;

public sealed record PlayerDiedMessage(
    DeathStateDto Death) : ServerMessage;

public sealed record WaystonesStateMessage(
    List<WaystoneDto> DiscoveredWaystones,
    bool NearWaystone,
    bool OpenOverlay = false) : ServerMessage;

public sealed record SpeechBubbleMessage(
    string SpeakerId,
    string SpeakerName,
    string Text,
    int X,
    int Y,
    int Z,
    ChatChannel Channel,
    bool IsNpc = false) : ServerMessage;

public sealed record FieldEffectEventMessage(
    string PlayerId,
    string ClassId,
    string AbilityName,
    FieldAbilityEffectKind EffectKind,
    int X,
    int Y,
    int Z,
    string Message,
    int CooldownSecondsRemaining,
    List<RadarPingDto>? RadarPings = null) : ServerMessage;

public sealed record AwakeningProgressMessage(
    string Stage,
    int Percent,
    string Message,
    bool Completed = false) : ServerMessage;

public sealed record GrimoireInspectMessage(
    string PlayerId,
    string PlayerName,
    string BirthClassName,
    string SpecializedClassName,
    CharacterInnateMechanic Individuality,
    List<BuildBindingVowId> ActiveBuildVows) : ServerMessage;

public static class ProtocolSerializer
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public static string SerializeClient(ClientMessage message) =>
        JsonSerializer.Serialize(message, Options);

    public static ClientMessage? DeserializeClient(string json) =>
        JsonSerializer.Deserialize<ClientMessage>(json, Options);

    public static string SerializeServer(ServerMessage message) =>
        JsonSerializer.Serialize(message, Options);

    public static ServerMessage? DeserializeServer(string json) =>
        JsonSerializer.Deserialize<ServerMessage>(json, Options);
}
