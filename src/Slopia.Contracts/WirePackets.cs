namespace Slopia.Contracts;

public enum PacketOpcode : byte
{
    // Client -> Server (0x01 .. 0x3F)
    Ping = 0x01,
    AuthenticateAccount = 0x02,
    SelectCharacter = 0x03,
    MoveStepIntent = 0x04,
    SetTargetIntent = 0x05,
    UseSkillIntent = 0x06,
    SayChatIntent = 0x07,
    CreateCharacterIntent = 0x08,
    SetCombatModesIntent = 0x09,
    UseItemIntent = 0x0A,
    EquipItemIntent = 0x0B,
    LootCorpseIntent = 0x0C,
    PartyActionIntent = 0x0D,
    SummonCommandIntent = 0x0E,
    SelectSkillModifierIntent = 0x0F,
    TriggerRemoteSkillActionIntent = 0x10,
    AllocateTreeNodeIntent = 0x11,
    RespecTreeIntent = 0x12,
    DeleteCharacterIntent = 0x13,
    UpdateCharacterSettingsIntent = 0x14,
    AllocateAttributePointIntent = 0x15,
    RespecAttributesIntent = 0x16,
    UpdateHotbarIntent = 0x17,
    UpdateAutoCombatConfigIntent = 0x18,
    DropItemToGroundIntent = 0x19,
    PickupGroundItemIntent = 0x1A,
    NpcShopActionIntent = 0x1B,
    InteractWorldTileIntent = 0x1C,
    AdminSetIndividualitiesIntent = 0x1D,

    // Server -> Client (0x80 .. 0xFE)
    Pong = 0x80,
    AuthResult = 0x81,
    EnterWorld = 0x82,
    EntitySpawn = 0x83,
    EntityDespawn = 0x84,
    EntityStep = 0x85,
    VitalsAndCooldownDelta = 0x86,
    TileEffectVfx = 0x87,
    ContentVersionChanged = 0x88,
    SpeechBubble = 0x89,
    ViewportTiles = 0x8A,
    CombatHitEvent = 0x8B,
    ProjectileSpawn = 0x8C,
    ActorDied = 0x8D,
    ProgressDelta = 0x8E,
    InventorySync = 0x8F,
    CorpseSpawn = 0x90,
    CorpseDespawn = 0x91,
    SystemLogMessage = 0x92,
    PvpMarkChanged = 0x93,
    SkillBarOverrideDelta = 0x94,
    SecondaryMetersDelta = 0x95,
    PerceptualProjectionDelta = 0x96,
    CharacterTreeSync = 0x97,
    CharacterSettingsSync = 0x98,
    CharacterAttributesSync = 0x99,
    CharacterHotbarSync = 0x9A,
    AutoCombatConfigSync = 0x9B,
    GroundItemSpawn = 0x9C,
    GroundItemDespawn = 0x9D,
    NpcShopCatalogSync = 0x9E,
    RichViewportTiles = 0x9F,
    SkillCinematicVfx = 0xA0,
    ActiveDomainSync = 0xA1,
    ActiveTetherSync = 0xA2,
    ActorAuraAndChannelSync = 0xA3,
    CinematicImpactEvent = 0xA4,
    TargetLockSync = 0xA5,
    ActorActiveEffectsSync = 0xA6,
    SelectTenShadowIntent = 0xA7,
    ActorSpecialKitSync = 0xA8,
    SelectPoraoRelicSlotIntent = 0xA9,
    PhysicsWorldEntitiesSync = 0xAA,
    WaystoneListSync = 0xAB,
    TeleportToWaystoneIntent = 0xAC,
    WorldLandmarksSync = 0xAD,
    ArchonSubSkillIntent = 0xAE,
    ArchonWorldStateSync = 0xAF
}

public interface IWirePacket
{
    PacketOpcode Opcode { get; }
}

// --- Client -> Server Intents ---

public sealed record PingPacket(ulong ClientTimestampMs) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.Ping;
}

public sealed record AuthenticateAccountPacket(
    string Login,
    string Password,
    string ClientContentHash,
    bool RegisterIfMissing = false) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.AuthenticateAccount;
}

public sealed record CreateCharacterIntentPacket(
    string Name,
    string PrimarySourceId,
    string SecondarySourceId,
    string VocationId = "guerreiro") : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.CreateCharacterIntent;
}

public sealed record SelectCharacterPacket(string CharacterId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SelectCharacter;
}

public sealed record DeleteCharacterIntentPacket(string CharacterId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.DeleteCharacterIntent;
}

public sealed record UpdateCharacterSettingsIntentPacket(byte DisplayMode, byte FontSize = 1) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.UpdateCharacterSettingsIntent;
}

public sealed record MoveStepIntentPacket(GridDirection Direction, uint Sequence) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.MoveStepIntent;
}

public sealed record SetTargetIntentPacket(ulong TargetEntityId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SetTargetIntent;
}

public sealed record UseSkillIntentPacket(
    string SkillId,
    GridDirection Facing,
    ulong TargetEntityId,
    TileCoord? CrosshairTile) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.UseSkillIntent;
}

public sealed record SayChatIntentPacket(byte Channel, string Text, string? WhisperTarget) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SayChatIntent;
}

public sealed record SetCombatModesIntentPacket(FightStance Stance, ChaseMode Chase) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SetCombatModesIntent;
}

public sealed record UseItemIntentPacket(
    string InstanceOrTemplateId,
    ulong TargetEntityId,
    TileCoord? TargetTile) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.UseItemIntent;
}

public sealed record EquipItemIntentPacket(
    string InstanceId,
    bool Equip,
    EquipmentSlotKind? TargetSlot = null) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.EquipItemIntent;
}

public sealed record LootCorpseIntentPacket(string CorpseId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.LootCorpseIntent;
}

public sealed record PartyActionIntentPacket(PartyActionKind Action, string TargetCharacterName) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.PartyActionIntent;
}

public sealed record SummonCommandIntentPacket(
    SummonCommandKind Command,
    ulong TargetEntityId,
    TileCoord? AnchorTile) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SummonCommandIntent;
}

public sealed record SelectSkillModifierIntentPacket(
    string SkillId,
    string VariantId,
    double IntensityRatio) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SelectSkillModifierIntent;
}

public sealed record TriggerRemoteSkillActionIntentPacket(
    string SkillIdOrMarkTag,
    byte SubActionCode,
    TileCoord? TargetTile) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.TriggerRemoteSkillActionIntent;
}

public sealed record AllocateTreeNodeIntentPacket(string TargetNodeOrBridgeId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.AllocateTreeNodeIntent;
}

public sealed record RespecTreeIntentPacket() : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.RespecTreeIntent;
}

public sealed record AdminSetIndividualitiesIntentPacket(
    IReadOnlyList<string> IndividualityIds) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.AdminSetIndividualitiesIntent;
}

// --- Server -> Client Authoritative Events / Deltas ---

public sealed record AccountCharacterEntry(
    string CharacterId,
    string Name,
    int Level,
    string PrimarySourceId,
    string SecondarySourceId,
    string VocationId = "guerreiro");

public sealed record CharacterTreeSyncPacket(
    string VocationId,
    ulong TreeSeed,
    int SpentPoints,
    int MaxSkillPoints,
    int RespecCount,
    int NextRespecGoldCost,
    IReadOnlyList<string> AssignedVariantIds,
    IReadOnlyList<string> AllocatedNodeOrBridgeIds,
    IReadOnlyList<string> VisibleBridgeIds,
    bool IsAdminAccount = false) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.CharacterTreeSync;
}

public sealed record CharacterSettingsSyncPacket(byte DisplayMode, byte FontSize = 1) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.CharacterSettingsSync;
}

public sealed record PongPacket(ulong ClientTimestampMs, ulong ServerTick) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.Pong;
}

public sealed record AuthResultPacket(
    bool Success,
    string ErrorCodeI18nKey,
    string AccountId,
    IReadOnlyList<AccountCharacterEntry> Characters) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.AuthResult;
}

public sealed record EnterWorldPacket(
    ulong SelfEntityId,
    ulong CurrentTick,
    byte TickRateHz,
    TileCoord Position,
    string ContentBundleHash) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.EnterWorld;
}

public sealed record ViewportTilesPacket(
    TileCoord TopLeft,
    byte Width,
    byte Height,
    byte[] Tiles) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ViewportTiles;
}

public sealed record EntitySpawnPacket(
    ulong EntityId,
    string NameOrI18nKey,
    bool IsMonster,
    TileCoord Position,
    GridDirection Facing,
    ushort OutfitOrSpriteId,
    byte FootprintW,
    byte FootprintH,
    int Hp,
    int MaxHp,
    PvpAggressorMark AggressorMark = PvpAggressorMark.None,
    ulong OwnerEntityId = 0) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.EntitySpawn;
}

public sealed record EntityDespawnPacket(ulong EntityId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.EntityDespawn;
}

public sealed record EntityStepPacket(
    ulong EntityId,
    TileCoord From,
    TileCoord To,
    GridDirection Facing,
    ushort StepDurationTicks) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.EntityStep;
}

public sealed record VitalsAndCooldownDeltaPacket(
    ulong EntityId,
    int Hp,
    int MaxHp,
    int PrimaryResource,
    int MaxPrimaryResource,
    string? TriggeredExhaustGroupId,
    ushort ExhaustTicks,
    string? TriggeredSkillId,
    ushort SkillCooldownTicks,
    ushort GlobalCooldownTicks = 0) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.VitalsAndCooldownDelta;
}

public sealed record CombatHitEventPacket(
    ulong AttackerEntityId,
    ulong TargetEntityId,
    TileCoord TargetPos,
    int Amount,
    bool IsHeal,
    bool IsCritical,
    byte ElementCode,
    int TargetHpAfter,
    int TargetMaxHp) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.CombatHitEvent;
}

public sealed record ProjectileSpawnPacket(
    TileCoord From,
    TileCoord To,
    ushort TravelTicks,
    SkillVisualSpec Visual) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ProjectileSpawn;
}

public sealed record ActorDiedPacket(
    ulong EntityId,
    string KillerNameOrKey,
    TileCoord RespawnPosition) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ActorDied;
}

public sealed record ProgressDeltaPacket(
    ulong EntityId,
    int Level,
    long Xp,
    long NextLevelXp) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ProgressDelta;
}

public sealed record TileEffectVfxPacket(
    string SkillId,
    SkillVisualSpec Visual,
    ushort DurationTicks,
    IReadOnlyList<TileCoord> AffectedTiles) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.TileEffectVfx;
}

public sealed record ContentVersionChangedPacket(
    string NewBundleHash,
    int NewRevision) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ContentVersionChanged;
}

public sealed record SpeechBubblePacket(
    ulong SpeakerEntityId,
    string SpeakerName,
    TileCoord Origin,
    byte Channel,
    string Text) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SpeechBubble;
}

public sealed record InventoryItemWireEntry(
    string InstanceId,
    string TemplateId,
    int Quantity,
    byte? EquippedSlotCode,
    IReadOnlyList<string>? RolledSkillIds = null);

public sealed record InventorySyncPacket(
    int Gold,
    int CurrentWeightOz,
    int MaxCapacityOz,
    FightStance Stance,
    ChaseMode Chase,
    string? PartyId,
    IReadOnlyList<InventoryItemWireEntry> Items) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.InventorySync;
}

public sealed record CorpseSpawnPacket(
    string CorpseId,
    TileCoord Position,
    ushort SpriteItemId,
    string OwnerNameOrKey,
    int GoldAmount,
    int ItemCount) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.CorpseSpawn;
}

public sealed record CorpseDespawnPacket(string CorpseId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.CorpseDespawn;
}

public sealed record SystemLogMessagePacket(byte Category, string Message) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SystemLogMessage;
}

public sealed record PvpMarkChangedPacket(ulong EntityId, PvpAggressorMark AggressorMark) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.PvpMarkChanged;
}

public sealed record SkillBarOverrideDeltaPacket(
    ulong EntityId,
    string OverrideSourceId,
    bool LockedUntilCondition,
    IReadOnlyList<string> ActiveSkillIds) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SkillBarOverrideDelta;
}

public sealed record SecondaryMeterWireEntry(
    string MeterId,
    int CurrentValue,
    int MinValue,
    int MaxValue);

public sealed record SecondaryMetersDeltaPacket(
    ulong EntityId,
    IReadOnlyList<SecondaryMeterWireEntry> Meters) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SecondaryMetersDelta;
}

public sealed record PerceptualProjectionDeltaPacket(
    byte FilterKind,
    ulong SubjectEntityId,
    ushort DurationTicks,
    IReadOnlyList<TileCoord> PredictedOrSpoofedTiles,
    string MetadataTag) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.PerceptualProjectionDelta;
}

// --- Atributos Separados, Hotbar Personalizável e Combate Automático ---

public sealed record HotbarSlotWireEntry(
    byte SlotIndex,
    byte Kind, // 0 = Skill, 1 = ItemTemplate, 2 = Empty
    string TargetId,
    int KeyCode);

public sealed record AutoCombatConfigWireData(
    bool AutoCombatEnabled,
    IReadOnlyList<string> SkillPriorityOrder,
    bool AutoHpPotionEnabled,
    byte HpPotionThresholdPercent,
    bool AutoMpPotionEnabled,
    byte MpPotionThresholdPercent,
    bool AutoLootEnabled = false,
    bool AutoEquipBestItemsEnabled = false,
    bool AutoTargetNextEnemyEnabled = false,
    bool LootRarityFilterEnabled = false,
    byte IgnoredLootRarityMask = 0);

public sealed record AllocateAttributePointIntentPacket(
    byte AttributeCode,
    ushort Amount = 1) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.AllocateAttributePointIntent;
}

public sealed record RespecAttributesIntentPacket() : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.RespecAttributesIntent;
}

public sealed record UpdateHotbarIntentPacket(
    IReadOnlyList<HotbarSlotWireEntry> Slots) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.UpdateHotbarIntent;
}

public sealed record UpdateAutoCombatConfigIntentPacket(
    AutoCombatConfigWireData Config) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.UpdateAutoCombatConfigIntent;
}

public sealed record CharacterAttributesSyncPacket(
    int Level,
    int SpentPoints,
    int MaxAttributePoints,
    int Might,
    int Fortitude,
    int Focus,
    int Willpower,
    int Agility,
    int Precision,
    int AttackPower,
    int Defense,
    int CritChancePermille,
    int CooldownReductionMs,
    int EnergyRegenPerSec,
    int DefensePoints = 0,
    int MaxEnergyPoints = 0,
    int CooldownHastePoints = 0,
    int AttackSpeedPoints = 0,
    int VitalRegenPoints = 0,
    int CritDamagePoints = 0,
    int MagicResistPoints = 0,
    int LifestealPoints = 0,
    int TenacityPoints = 0,
    int DefensePenetrationPoints = 0,
    int SummonPowerPoints = 0,
    int EvasionPoints = 0,
    int PhysicalMitigationPermille = 0,
    int MagicDefense = 0,
    int MagicMitigationPermille = 0,
    int CritDamagePercent = 150,
    int CooldownReductionPermille = 0,
    int HpRegenPerSec = 2,
    int AttackSpeedBonusPermille = 0,
    int EffectiveAutoAttackMs = 1600,
    int MoveSpeedBonusPermille = 0,
    int SkillPowerBonusPermille = 0,
    int LifestealPermille = 0,
    int TenacityPermille = 0,
    int DefensePenetrationPermille = 0,
    int SummonPowerBonusPermille = 0,
    int EvasionPermille = 0,
    int StatusDurationPoints = 0,
    int StatusDurationBonusPermille = 0,
    int StatusPotencyPoints = 0,
    int StatusPotencyBonusPermille = 0,
    int SummonDurationPoints = 0,
    int SummonDurationBonusPermille = 0,
    int AreaSizePoints = 0,
    int AreaSizeBonusPermille = 0,
    int SkillResetPoints = 0,
    int SkillResetChancePermille = 0,
    int LuckPoints = 0,
    int LuckBonusPermille = 0) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.CharacterAttributesSync;

    public int GetAllocatedPoints(byte attrCode) => attrCode switch
    {
        0 => Might,
        1 => Fortitude,
        2 => Focus,
        3 => Willpower,
        4 => Agility,
        5 => Precision,
        6 => DefensePoints,
        7 => MaxEnergyPoints,
        8 => CooldownHastePoints,
        9 => AttackSpeedPoints,
        10 => VitalRegenPoints,
        11 => CritDamagePoints,
        12 => MagicResistPoints,
        13 => LifestealPoints,
        14 => TenacityPoints,
        15 => DefensePenetrationPoints,
        16 => SummonPowerPoints,
        17 => EvasionPoints,
        18 => StatusDurationPoints,
        19 => StatusPotencyPoints,
        20 => SummonDurationPoints,
        21 => AreaSizePoints,
        22 => SkillResetPoints,
        23 => LuckPoints,
        _ => 0
    };
}

public sealed record CharacterHotbarSyncPacket(
    IReadOnlyList<HotbarSlotWireEntry> Slots) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.CharacterHotbarSync;
}

public sealed record AutoCombatConfigSyncPacket(
    AutoCombatConfigWireData Config) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.AutoCombatConfigSync;
}

public sealed record DropItemToGroundIntentPacket(
    string InstanceId,
    TileCoord TargetTile) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.DropItemToGroundIntent;
}

public sealed record PickupGroundItemIntentPacket(
    string GroundItemId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.PickupGroundItemIntent;
}

public sealed record GroundItemSpawnPacket(
    string GroundItemId,
    TileCoord Position,
    string TemplateId,
    ushort SpriteItemId,
    int Quantity) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.GroundItemSpawn;
}

public sealed record GroundItemDespawnPacket(
    string GroundItemId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.GroundItemDespawn;
}

public sealed record NpcShopOfferWireEntry(
    string ItemTemplateId,
    int BuyPriceGold,
    int SellPriceGold);

public sealed record NpcShopActionIntentPacket(
    string NpcId,
    byte ActionKind, // 0 = Abrir catalogo, 1 = Comprar, 2 = Vender
    string ItemTemplateOrInstanceId,
    ushort Quantity = 1) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.NpcShopActionIntent;
}

public sealed record NpcShopCatalogSyncPacket(
    string NpcId,
    string ShopTitle,
    string CategoryTag,
    IReadOnlyList<NpcShopOfferWireEntry> Offers) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.NpcShopCatalogSync;
}

public sealed record InteractWorldTileIntentPacket(
    TileCoord Tile,
    string? OptionId = null) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.InteractWorldTileIntent;
}

/// <summary>
/// Viewport multi-camada (4 bytes por célula: Ground, Prop, VariantAndLight, PackedFlagsAndBiome)
/// incluindo fatia opcional do andar superior (Z+1) para cobertura de tetos/montanhas estilo Tibia.
/// </summary>
public sealed record RichViewportTilesPacket(
    TileCoord TopLeft,
    byte Width,
    byte Height,
    byte[] RichCells,
    byte[]? UpperFloorCells = null) : IWirePacket
{
    public const int BytesPerCell = 4;
    public PacketOpcode Opcode => PacketOpcode.RichViewportTiles;
}

// --- Anime HD VFX & Multi-Phase Choreography Packets (0xA0..0xA4) ---

public sealed record SkillCinematicVfxPacket(
    string SkillId,
    string VfxAssetId,
    string? SecondaryAssetId,
    VfxAnchorMode AnchorMode,
    VfxBlendMode BlendMode,
    TileCoord OriginTile,
    TileCoord TargetTile,
    ulong AnchorEntityId,
    float WorldScaleTiles,
    ushort DurationTicks,
    float RotationRad = 0f,
    string? TintHex = null) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SkillCinematicVfx;
}

public sealed record ActiveDomainWireEntry(
    ulong OwnerEntityId,
    string SkillId,
    string DomainThemeId,
    string? CenterpieceAssetId,
    string? BackdropAssetId,
    TileCoord Center,
    byte RadiusSqm,
    ushort RemainingTicks,
    ushort TotalDurationTicks,
    string PrimaryColorHex);

public sealed record ActiveDomainSyncPacket(
    IReadOnlyList<ActiveDomainWireEntry> Domains) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ActiveDomainSync;
}

public sealed record ActiveTetherWireEntry(
    ulong SourceEntityId,
    ulong TargetEntityId,
    TileCoord TargetFallbackTile,
    string ColorHex,
    string StyleKind,
    ushort RemainingTicks);

public sealed record ActiveTetherSyncPacket(
    IReadOnlyList<ActiveTetherWireEntry> Tethers) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ActiveTetherSync;
}

public sealed record ActorAuraAndChannelSyncPacket(
    ulong EntityId,
    string? ChannelSkillId,
    float ChannelProgress01,
    string? ChannelAssetId,
    IReadOnlyList<string> ActiveAuraAssetIds,
    bool HasAfterimageTrail,
    bool HasInfinityBarrier,
    bool InZoneState,
    IReadOnlyList<string>? ActiveToggleSkillIds = null) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ActorAuraAndChannelSync;
}

public sealed record CinematicImpactEventPacket(
    TileCoord Epicenter,
    ushort HitstopMs,
    ScreenFlashMode FlashMode,
    ushort FlashDurationMs,
    byte CameraShakePx,
    ushort CameraShakeDurationMs) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.CinematicImpactEvent;
}

public sealed record TargetLockSyncPacket(ulong TargetEntityId) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.TargetLockSync;
}

public sealed record ActiveEffectWireEntry(
    string EffectId,
    byte Category, // 0 = Buff, 1 = Passive, 2 = ActivePassiveToggle
    string Title,
    string Details,
    string? IconSkillId,
    string AccentColorHex,
    uint RemainingMs,
    uint TotalDurationMs);

public sealed record LiveStatSnapshotWireEntry(
    byte StatCode,  // 0..23 matching StatAttribute
    int BaseValue,  // Valor base sem buffs/debuffs (inteiro plano, décimos de % ou /s conforme UnitKind)
    int BuffDelta,  // Diferença de buffs (+) ou debuffs (-) ativos
    int TotalValue, // Valor atual total em combate (BaseValue + BuffDelta)
    byte UnitKind); // 0 = FlatInt, 1 = PercentTenth (ex.: 850 = 85.0%), 2 = PerSec (ex.: +12/s)

public sealed record ActorActiveEffectsSyncPacket(
    IReadOnlyList<ActiveEffectWireEntry> Effects,
    IReadOnlyList<LiveStatSnapshotWireEntry>? LiveStats = null) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ActorActiveEffectsSync;
}

/// <summary>
/// Intenção do jogador para selecionar qual das 10 Sombras será invocada pela skill "Invocar Sombra" do Megumi
/// (-1 = Aleatório, 0..9 = TenShadowKind específico). Afeta exclusivamente essa skill.
/// </summary>
public sealed record SelectTenShadowIntentPacket(sbyte ShadowIndex) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SelectTenShadowIntent;
}

public sealed record CapturedSpiritWireEntry(
    string SpiritId,
    string DisplayName,
    int Level,
    ushort OutfitId,
    int CurrentHp,
    int MaxHp,
    bool IsDeployed,
    int SkillCount);

public sealed record PoraoRelicWireEntry(string RelicId, int GlitchSeed);

public sealed record PoraoFamiliarVisualWireEntry(string RelicId, byte FamiliarKind);

public sealed record SelectPoraoRelicSlotIntentPacket(sbyte SlotIndex) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.SelectPoraoRelicSlotIntent;
}

/// <summary>
/// Sincronização autoritativa dos subsistemas especiais de kit no HUD:
/// skills copiadas (aba grid Ctrl+1..0 do Yuta), sombra selecionada (aba 10 Sombras do Megumi),
/// monstros capturados no Acervo (aba Maldições do Geto), relíquias imaginárias do Porão (20 slots FIFO)
/// e familiares visuais do Porão (que acompanham o personagem e atacam somente quando ele ataca).
/// </summary>
public sealed record ActorSpecialKitSyncPacket(
    IReadOnlyList<string> CopiedSkillIds,
    sbyte SelectedTenShadowIndex,
    IReadOnlyList<CapturedSpiritWireEntry> CapturedSpirits,
    IReadOnlyList<PoraoRelicWireEntry>? PoraoRelics = null,
    sbyte SelectedPoraoSlotIndex = -1,
    sbyte PoraoNextReplaceSlotIndex = 0,
    uint NextPoraoRelicMs = 0,
    bool PoraoGeneratorActive = false,
    string? PoraoActiveTransformations = null,
    IReadOnlyList<PoraoFamiliarVisualWireEntry>? ActivePoraoFamiliars = null,
    bool HolyMantleShieldUp = false) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ActorSpecialKitSync;
}

public enum PoraoPhysicsVisualKind : byte
{
    Tear = 0,
    CSectionFetus = 1,
    CSectionKnife = 2,
    CSectionBrimstone = 3,
    CSectionSword = 4,
    TechXRing = 5,
    BrimstoneRing = 6,
    MomsKnife = 7,
    DrFetusBomb = 8,
    EpicFetusReticle = 9,
    IpecacGlob = 10,
    HaemoBlob = 11,
    Scythe = 12,
    BoneShard = 13,
    PopEyeball = 14,
    LudovicoOrb = 15,
    BlueFly = 16,
    BlueSpider = 17,
    SpectralOrb = 18,
    DiamondTear = 19,
    MawRing = 20
}

[Flags]
public enum PoraoPhysicsVisualFlags : byte
{
    None = 0,
    HasGodheadHalo = 1 << 0,
    HasTechZeroLink = 1 << 1,
    IsHoming = 1 << 2,
    IsGlitched = 1 << 3,
    IsFlashingFuse = 1 << 4,
    IsSpectral = 1 << 5
}

public sealed record PhysicsProjectileWireEntry(
    uint ProjId,
    byte VisualKind,
    float X,
    float Y,
    sbyte Z,
    float Vx,
    float Vy,
    float Scale,
    uint ColorRgba,
    byte Flags);

public sealed record GroundCreepWireEntry(
    int TileX,
    int TileY,
    sbyte Z,
    byte CreepKind,
    float RemainingRatio01);

/// <summary>
/// Sincronização autoritativa 20 Hz de projéteis físicos sub-tile (lágrimas reais, fetos C Section,
/// anéis Tech X, facas bumerangue, bombas Dr. Fetus, moscas azuis, aranhas, orbe Ludovico) e poças de creep no chão.
/// </summary>
public sealed record PhysicsWorldEntitiesSyncPacket(
    IReadOnlyList<PhysicsProjectileWireEntry> Projectiles,
    IReadOnlyList<GroundCreepWireEntry> Creeps) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.PhysicsWorldEntitiesSync;
}

// --- Mundo Infinito por Seed (WorldGen v3), Waystones & Placas de Regiao/Hunt/Dungeon (0xAB..0xAD) ---

public sealed record WaystoneWireEntry(
    string WaystoneId,
    string DisplayName,
    byte Kind, // 0 = City, 1 = Dungeon
    byte Biome,
    int RecommendedLevel,
    TileCoord Position);

public sealed record WaystoneListSyncPacket(
    ulong WorldSeed,
    string ActiveRegionName,
    bool OpenModalNow,
    uint ReturnCapitalCooldownSec,
    IReadOnlyList<WaystoneWireEntry> UnlockedWaystones) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.WaystoneListSync;
}

public sealed record TeleportToWaystoneIntentPacket(
    string WaystoneId,
    TileCoord? SourceWaystoneTile = null,
    bool IsReturnToCapitalShortcut = false) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.TeleportToWaystoneIntent;
}

public sealed record WorldBannerWireEntry(
    byte Kind, // 0 = WaystoneUnlocked, 1 = WaystoneLocked, 2 = HuntEntrance, 3 = DungeonEntrance, 4 = CitySign
    TileCoord Position,
    string Title,
    string Subtitle,
    string AccentHex);

public sealed record WorldLandmarksSyncPacket(
    string ActiveRegionName,
    int ActiveRegionLevelMin,
    int ActiveRegionLevelMax,
    ulong WorldSeed,
    IReadOnlyList<WorldBannerWireEntry> Banners) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.WorldLandmarksSync;
}

// --- Arconte da Origem (Soberano Primordial) — Sub-skills Seis Caminhos & Estado Visual Completo (0xAE..0xAF) ---

public enum ArchonSubActionKind : byte
{
    None = 0,
    SixPathsYangHealTouch = 1,
    SixPathsAmenotejikaraSwap = 2,
    SixPathsRinneganGenjutsu = 3,
    SixPathsDevaShinraTensei = 4,
    SixPathsDevaBanshoTenin = 5,
    SixPathsPretaAbsorb = 6,
    SixPathsFourPathsPulse = 7,
    SixPathsSusanooIndraArrow = 8,
    SixPathsChibakuTensei = 9,
    TimeReversalWithSelfPosition = 10
}

[Flags]
public enum ArchonEntityMarkFlags : ushort
{
    None = 0,
    Kneeling = 1 << 0,
    MyceliumInfected = 1 << 1,
    SovereignWillControlled = 1 << 2,
    AbsoluteSentence = 1 << 3,
    HostileIntentOutline = 1 << 4,
    ArchonIdentityActive = 1 << 5,
    CreationCreature = 1 << 6,
    ReflectionClone = 1 << 7,
    InviolableFilm = 1 << 8,
    SixPathsActive = 1 << 9,
    InfiniteSourceActive = 1 << 10,
    PantheonBlessed = 1 << 11
}

public sealed record ArchonSubSkillIntentPacket(
    ArchonSubActionKind SubAction,
    ulong TargetEntityId,
    ulong SecondaryTargetEntityId = 0,
    TileCoord? TargetTile = null,
    byte ModifierFlags = 0) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ArchonSubSkillIntent;
}

public sealed record ArchonBlackHoleWireEntry(
    ulong HoleId,
    TileCoord Center,
    byte RadiusSqm,
    uint RemainingMs);

public sealed record ArchonMyceliumNestWireEntry(
    TileCoord Position,
    byte Stage);

public sealed record ArchonEntityMarkWireEntry(
    ulong EntityId,
    ushort Flags,
    ulong SovereignTargetEntityId,
    byte EternalFlameStage,
    ushort SentenceRemainingSec,
    int TimeStopAccumulatedDamage,
    string? EmblemLabel,
    string? AccentHex);

public sealed record ArchonCalamityPulseWireEntry(
    byte Kind, // 0..9 = 10 calamidades, 10 = DragonDive, 11 = RetaliationBeam, 12 = BiomassOrb
    TileCoord Origin,
    TileCoord Target,
    float Progress01,
    string? ColorHex);

public sealed record ArchonWorldStateSyncPacket(
    bool SelfHasArchonIdentity,
    bool SelfHasInfiniteStats,
    bool SelfIsTrueInvisible,
    bool SelfHasSixPathsActive,
    bool SelfHasInviolableActive,
    bool SelfHasSubmissionAuraActive,
    bool SelfHasDragonDiveActive,
    bool SelfHasEternalFlameAuraActive,
    uint SelfPantheonBlessingRemainingMs,
    uint WorldTimeStopRemainingMs,
    ulong TimeStopOwnerEntityId,
    bool SelfIsUnderSovereignWill,
    ulong SelfSovereignWillTargetId,
    string? RouletteSkillName,
    string? RouletteClassName,
    uint RouletteRemainingMs,
    uint BigBangFxRemainingMs,
    uint RewindFxRemainingMs,
    IReadOnlyList<ArchonBlackHoleWireEntry> BlackHoles,
    IReadOnlyList<ArchonMyceliumNestWireEntry> MyceliumNests,
    IReadOnlyList<ArchonEntityMarkWireEntry> MarkedEntities,
    IReadOnlyList<ArchonCalamityPulseWireEntry> ActivePulses) : IWirePacket
{
    public PacketOpcode Opcode => PacketOpcode.ArchonWorldStateSync;
}
