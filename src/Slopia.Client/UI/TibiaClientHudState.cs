using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Client.UI;

public sealed class ClientPhysicsProjectileView
{
    public required uint ProjId { get; init; }
    public PoraoPhysicsVisualKind VisualKind { get; set; }
    public Vector2 PrevPos { get; set; }
    public Vector2 CurPos { get; set; }
    public sbyte Z { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Scale { get; set; }
    public uint ColorRgba { get; set; }
    public byte Flags { get; set; }
    public double LastSyncSec { get; set; }
}

public sealed class ClientEntityView
{
    public required ulong EntityId { get; init; }
    public required string RawNameOrKey { get; set; }
    public bool IsMonster { get; init; }
    public TileCoord LogicalPos { get; set; }
    public Vector2 RenderPos { get; set; }
    public TileCoord StepFrom { get; set; }
    public Vector2 StepFromRenderPos { get; set; }
    public double StepElapsedSec { get; set; }
    public double StepTotalSec { get; set; }
    public double WalkAnimHoldRemainingSec { get; set; }
    public GridDirection Facing { get; set; } = GridDirection.South;
    public ushort OutfitId { get; set; }
    public byte FootprintW { get; set; } = 1;
    public byte FootprintH { get; set; } = 1;
    public int Hp { get; set; } = 100;
    public int MaxHp { get; set; } = 100;
    public PvpAggressorMark AggressorMark { get; set; } = PvpAggressorMark.None;
    public ulong OwnerEntityId { get; set; }
}

public sealed record ClientCorpseView(
    string CorpseId,
    TileCoord Position,
    ushort SpriteItemId,
    string OwnerNameOrKey,
    int GoldAmount,
    int ItemCount);

public sealed record ClientGroundItemView(
    string GroundItemId,
    TileCoord Position,
    string TemplateId,
    ushort SpriteItemId,
    int Quantity);

public sealed record ActiveVfxView(
    SkillVisualSpec Visual,
    IReadOnlyList<TileCoord> Tiles,
    double SpawnTimeSec,
    double DurationSec);

public sealed record ActiveCinematicVfxView(
    SkillCinematicVfxPacket Packet,
    double SpawnTimeSec,
    double DurationSec);

public sealed record EntityAfterimageSample(
    Vector2 RenderPos,
    GridDirection Facing,
    double TimestampSec);

public sealed record ClientActorAuraState(
    string? ChannelSkillId,
    float ChannelProgress01,
    string? ChannelAssetId,
    IReadOnlyList<string> ActiveAuraAssetIds,
    bool HasAfterimageTrail,
    bool HasInfinityBarrier,
    bool InZoneState);

public sealed record ClientActiveEffectView(
    ActiveEffectWireEntry Wire,
    double ReceivedAtSec,
    double ExpiresAtSec)
{
    public bool IsTimed => Wire.TotalDurationMs > 0;
    public double TotalDurationSec => Wire.TotalDurationMs / 1000.0;
    public double GetRemainingSec(double nowSec) => IsTimed ? Math.Max(0.0, ExpiresAtSec - nowSec) : 0.0;
    public float GetRemainingRatio01(double nowSec) =>
        !IsTimed ? 1.0f : (TotalDurationSec > 0.001 ? Math.Clamp((float)(GetRemainingSec(nowSec) / TotalDurationSec), 0f, 1f) : 0f);
}

public sealed record ActiveProjectileView(
    TileCoord From,
    TileCoord To,
    SkillVisualSpec Visual,
    double SpawnTimeSec,
    double DurationSec);

public sealed record FloatingSplatView(
    TileCoord Tile,
    string Text,
    Color Color,
    double SpawnTimeSec);

public sealed record SpeechBubbleView(
    ulong SpeakerEntityId,
    string SpeakerName,
    TileCoord Origin,
    byte Channel,
    string Text,
    double SpawnTimeSec);

public sealed record ChatLogLine(
    byte TabChannel, // 0 = Local, 1 = Party, 2 = Server Log
    string FormattedText,
    Color Color);

public enum HotbarSlotKind : byte
{
    Skill = 0,
    ItemTemplate = 1,
    Empty = 2
}

public sealed record HotbarSlotBinding(
    byte SlotIndex,
    HotbarSlotKind Kind,
    string TargetId,
    Keys BoundKey = Keys.None);

public sealed record HudEnergyAuraView(
    bool Visible,
    Color AuraColor,
    float Intensity,
    bool InZoneState,
    bool BodyReinforcementActive);

public sealed record AwakeningScreenState(
    bool IsOpen,
    CharacterOriginKind Origin,
    string OriginName,
    string? ClanName,
    PowerGrade Grade,
    IReadOnlyList<string> IndividualityNames,
    int EnergyReserve,
    int EnergyOutput,
    int EnergyControl);

/// <summary>
/// Estado completo e testável da interface estilo Tibia:
/// - Minimapa multi-andar (memória de tiles explorados por Z = -3..+2)
/// - Equipamentos (9 slots Paperdoll), Mochila, Ouro e Capacidade por Peso (Cap)
/// - Modos de Luta (Ofensivo, Equilibrado, Defensivo) e Perseguição (Ficar Parado, Seguir)
/// - Battle List, Corpos com Loot, Mira Crosshair (Self, Alvo, Tile) e Hotbar 8 slots (Skills, Poções, Runas)
/// - Console de Chat e Server Log com abas + comandos de Party
/// - Input Buffering / Pipelining de passos para movimento e ataque responsivos sob 150 ms de latência RTT.
/// </summary>
public sealed class TibiaClientHudState
{
    // Pipeline lookahead de 75ms (meio RTT de 150ms) para eliminar pausas entre tiles consecutivos
    public const double LatencyPipelineLookaheadSec = 0.075;

    public ImmutableWorldContent Content { get; private set; }
    public bool InWorld { get; private set; }
    public ulong SelfEntityId { get; private set; }
    public ulong LockedTargetId { get; set; }
    public int SelfResource { get; private set; } = 100;
    public int SelfMaxResource { get; private set; } = 100;
    public int SelfLevel { get; private set; } = 1;
    public long SelfXp { get; private set; }
    public long SelfNextXp { get; private set; } = 70;
    public int Gold { get; private set; }
    public int CurrentWeightOz { get; private set; }
    public int MaxCapacityOz { get; private set; } = 1200;
    public FightStance Stance { get; private set; } = FightStance.Balanced;
    public ChaseMode Chase { get; private set; } = ChaseMode.Stand;
    public string? PartyId { get; private set; }

    public TileCoord ViewportTopLeft { get; private set; }
    public byte ViewportW { get; private set; }
    public byte ViewportH { get; private set; }
    public byte[] ViewportTiles { get; private set; } = [];

    public TileCoord RichViewportTopLeft { get; private set; }
    public byte RichViewportW { get; private set; }
    public byte RichViewportH { get; private set; }
    public RichTileCell[] RichViewportTiles { get; private set; } = [];
    public double WorldDayHour { get; set; } = 12.0;

    public Dictionary<ulong, ClientEntityView> Entities { get; } = [];
    public Dictionary<string, ClientCorpseView> Corpses { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ClientGroundItemView> GroundItems { get; } = new(StringComparer.Ordinal);
    public NpcShopCatalogSyncPacket? ActiveNpcShop { get; private set; }
    public ulong WorldSeed { get; private set; }
    public ArchonWorldStateSyncPacket? ArchonState { get; private set; }
    public string ActiveRegionName { get; private set; } = "Capital Aurelia";
    public int ActiveRegionLevelMin { get; private set; } = 1;
    public int ActiveRegionLevelMax { get; private set; } = 25;
    public List<WaystoneWireEntry> UnlockedWaystones { get; } = [];
    public List<WorldBannerWireEntry> WorldBanners { get; } = [];
    public double ReturnCapitalCooldownUntilSec { get; private set; }
    public bool PendingOpenWaystoneModal { get; set; }
    public string? RedScreenAlertText { get; private set; }
    public double RedScreenAlertUntilSec { get; private set; }

    public const double SkillTooltipHoverDelaySec = 1.0;
    private string? _hoveredOutsideSkillId;
    private double _hoveredOutsideSkillSinceSec;
    public string? ActiveOutsideSkillTooltipId { get; private set; }

    public const double ItemTooltipHoverDelaySec = 0.35;
    private string? _hoveredItemKey;
    private double _hoveredItemSinceSec;
    public HoveredItemTooltipTarget? ActiveItemTooltipTarget { get; private set; }
    public Dictionary<TileCoord, TerrainTileKind> ExploredMinimap { get; } = [];
    public Dictionary<EquipmentSlotKind, InventoryItemWireEntry> EquippedSlots { get; } = [];
    public List<InventoryItemWireEntry> BackpackItems { get; } = [];
    public List<string> ActiveEquippedItemSkillIds { get; } = [];
    public List<HotbarSlotBinding> Hotbar { get; } = [];

    // Subsistemas especiais de kit sincronizados pelo servidor (Yuta, Megumi, Geto, Porão/TBoI)
    public List<string> CopiedSkillIds { get; } = [];
    public sbyte SelectedTenShadowIndex { get; set; } = -1;
    public List<CapturedSpiritWireEntry> CapturedSpirits { get; } = [];
    public List<PoraoRelicWireEntry> PoraoRelics { get; } = [];
    public List<PoraoFamiliarVisualWireEntry> ActivePoraoFamiliars { get; } = [];
    public bool HolyMantleShieldUp { get; private set; }
    public Dictionary<uint, ClientPhysicsProjectileView> LivePhysicsProjectiles { get; } = [];
    public List<GroundCreepWireEntry> LiveGroundCreeps { get; } = [];
    public sbyte SelectedPoraoSlotIndex { get; set; } = -1;
    public sbyte PoraoNextReplaceSlotIndex { get; private set; }
    public uint NextPoraoRelicMs { get; private set; }
    public bool PoraoGeneratorActive { get; private set; }
    public string PoraoActiveTransformations { get; private set; } = string.Empty;

    public bool HasTenShadowsSummonSkill =>
        UnlockedTreeSkillIds.Contains("sombras_invocar_shikigami") ||
        ActiveEquippedItemSkillIds.Contains("sombras_invocar_shikigami");

    public bool HasGetoCaptureSkill =>
        UnlockedTreeSkillIds.Contains("acervo_esfera_absorcao") ||
        ActiveEquippedItemSkillIds.Contains("acervo_esfera_absorcao");

    public bool HasPoraoRelicsSkill =>
        UnlockedTreeSkillIds.Contains("porao_lagrimas_base") ||
        ActiveEquippedItemSkillIds.Contains("porao_lagrimas_base");

    public bool HasYutaCopySkill =>
        UnlockedTreeSkillIds.Contains("espelho_lamina_copiada") ||
        ActiveEquippedItemSkillIds.Contains("espelho_lamina_copiada");

    public Dictionary<string, double> SkillCooldownUntilSec { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, double> ExhaustUntilSec { get; } = new(StringComparer.Ordinal);
    public HudEnergyAuraView EnergyAura { get; private set; } = new(true, new Color(80, 180, 255), 0.35f, false, false);
    public List<string> ActiveStatusIcons { get; } = [];
    public AwakeningScreenState? AwakeningScreen { get; private set; }

    public void UpdateEnergyCombatHudState(
        CharacterOriginKind origin,
        int energyReserve,
        int maxEnergyReserve,
        bool bodyReinforcementActive,
        bool inZoneState,
        bool isEnergyExhausted,
        bool isIndividualityBurnedOut,
        DomainCountermeasureKind activeCountermeasure,
        int activeVowCount)
    {
        ActiveStatusIcons.Clear();
        if (inZoneState) ActiveStatusIcons.Add("icon_zone_state");
        if (bodyReinforcementActive) ActiveStatusIcons.Add("icon_body_reinforcement");
        if (isEnergyExhausted) ActiveStatusIcons.Add("icon_energy_exhaustion");
        if (isIndividualityBurnedOut) ActiveStatusIcons.Add("icon_individuality_burnout");
        if (activeCountermeasure != DomainCountermeasureKind.None) ActiveStatusIcons.Add("icon_domain_countermeasure");
        if (activeVowCount > 0) ActiveStatusIcons.Add("icon_binding_vow");

        if (origin == CharacterOriginKind.CelestialRestriction || maxEnergyReserve <= 0)
        {
            EnergyAura = new HudEnergyAuraView(false, Color.Transparent, 0f, false, false);
            return;
        }

        var ratio = Math.Clamp((float)energyReserve / Math.Max(1, maxEnergyReserve), 0f, 1f);
        var color = inZoneState
            ? new Color(255, 64, 129)
            : bodyReinforcementActive
                ? new Color(120, 220, 255)
                : isEnergyExhausted
                    ? new Color(110, 110, 125)
                    : new Color(80, 165, 255);
        var intensity = inZoneState ? 1.0f : bodyReinforcementActive ? Math.Max(0.65f, ratio) : ratio * 0.55f;
        EnergyAura = new HudEnergyAuraView(true, color, intensity, inZoneState, bodyReinforcementActive);
    }

    public void OpenAwakeningScreen(
        CharacterOriginKind origin,
        string? clanId,
        PowerGrade grade,
        IReadOnlyList<string> individualityIds,
        int reserve,
        int output,
        int control)
    {
        var origDef = Content.OriginsAndClans.Origins.FirstOrDefault(o => o.Origin == origin);
        var origName = origDef is not null ? Content.Glossary.Resolve(origDef.NameKey) : origin.ToString();
        string? clanName = null;
        if (!string.IsNullOrWhiteSpace(clanId))
        {
            var clan = Content.OriginsAndClans.Clans.FirstOrDefault(c => c.Id.Equals(clanId, StringComparison.Ordinal));
            if (clan is not null) clanName = Content.Glossary.Resolve(clan.NameKey);
        }

        var indNames = individualityIds
            .Select(id => Content.Individualities.TryGetValue(id, out var ind) ? Content.Glossary.Resolve(ind.NameKey) : id)
            .ToList();

        AwakeningScreen = new AwakeningScreenState(true, origin, origName, clanName, grade, indNames, reserve, output, control);
    }

    public void CloseAwakeningScreen()
    {
        if (AwakeningScreen is not null)
            AwakeningScreen = AwakeningScreen with { IsOpen = false };
    }
    public Dictionary<string, SecondaryMeterWireEntry> SecondaryMeters { get; } = new(StringComparer.Ordinal);
    public CharacterTreeSyncPacket? TreeState { get; private set; }
    public CharacterAttributesSyncPacket? AttributesState { get; private set; }
    public AutoCombatConfigWireData AutoCombatConfig { get; private set; } = new(false, [], false, 65, false, 50);
    public List<string> UnlockedTreeSkillIds { get; } = [];
    public List<string> ActiveOverrideSkillBar { get; } = [];
    public bool IsSkillBarLockedByOverride { get; private set; }
    private List<HotbarSlotBinding>? _savedHotbarBeforeOverride;
    private bool _hasPersistedHotbarLoaded;
    public Vector2 CameraShakeOffsetPx { get; private set; }
    private double _cameraShakeRemainingSec;
    private byte _cameraShakeIntensityPx;
    public double GlobalCooldownUntilSec { get; private set; }

    public List<ActiveVfxView> ActiveVfx { get; } = [];
    public List<ActiveCinematicVfxView> ActiveCinematicVfx { get; } = [];
    public List<ActiveDomainWireEntry> ActiveDomains { get; } = [];
    public List<ActiveTetherWireEntry> ActiveTethers { get; } = [];
    public Dictionary<ulong, ClientActorAuraState> ActorAuras { get; } = [];
    public HashSet<string> ActiveToggleSkillIds { get; } = new(StringComparer.Ordinal);
    public List<ClientActiveEffectView> ActiveEffects { get; } = [];
    public List<LiveStatSnapshotWireEntry> LiveStats { get; } = [];
    public Dictionary<ulong, List<EntityAfterimageSample>> EntityAfterimages { get; } = [];
    public ScreenFlashMode ActiveScreenFlashMode { get; private set; } = ScreenFlashMode.None;
    public double ActiveScreenFlashUntilSec { get; private set; }
    public double ActiveScreenFlashDurationSec { get; private set; }
    public double HitstopUntilSec { get; private set; }
    private double _lastAfterimageSampleSec;
    public List<ActiveProjectileView> Projectiles { get; } = [];
    public List<FloatingSplatView> Splats { get; } = [];
    public List<SpeechBubbleView> SpeechBubbles { get; } = [];
    public List<ChatLogLine> ChatLines { get; } = [];

    public byte ActiveChatTab { get; set; } // 0 = Local, 1 = Party, 2 = Server Log
    public bool IsTypingChat { get; set; }
    public string ChatInputBuffer { get; set; } = string.Empty;

    // Mira Crosshair estilo Tibia (para Runas e Skills de tile/alvo)
    public string? ArmedCrosshairSkillId { get; private set; }
    public string? ArmedCrosshairItemId { get; private set; }
    public bool IsCrosshairArmed => ArmedCrosshairSkillId is not null || ArmedCrosshairItemId is not null;

    // Input Buffering / Pipelining para responsividade sob 150 ms de latência
    private uint _moveSeq;
    private double _lastConfirmedOrthoStepSec = 0.20;
    private double _nextMoveDispatchAllowedSec;
    private double _lastMoveDispatchAtSec = -10.0;
    private double _firstStepFromStandstillAtSec = -10.0;
    private bool _isContinuousWalkPipelined;
    private int _consecutiveAutoHoldSteps;
    private readonly Queue<double> _inFlightMoveSentAtSec = new();
    private GridDirection? _bufferedNextDirection;

    public TibiaClientHudState(ImmutableWorldContent content)
    {
        Content = content;
        RebuildDefaultHotbar();
    }

    public void UpdateContent(ImmutableWorldContent newContent)
    {
        Content = newContent;
        RebuildDefaultHotbar();
    }

    public static Keys GetDefaultHotbarKey(int slotIndex) => slotIndex switch
    {
        0 => Keys.F1,
        1 => Keys.F2,
        2 => Keys.F3,
        3 => Keys.F4,
        4 => Keys.F5,
        5 => Keys.F6,
        6 => Keys.F7,
        7 => Keys.F8,
        _ => Keys.None
    };

    public static string FormatKeyLabel(Keys key) => key switch
    {
        Keys.None => "-",
        Keys.D0 => "0",
        Keys.D1 => "1",
        Keys.D2 => "2",
        Keys.D3 => "3",
        Keys.D4 => "4",
        Keys.D5 => "5",
        Keys.D6 => "6",
        Keys.D7 => "7",
        Keys.D8 => "8",
        Keys.D9 => "9",
        Keys.OemTilde => "~",
        Keys.OemMinus => "-",
        Keys.OemPlus => "=",
        Keys.Space => "SPC",
        _ => key.ToString().ToUpperInvariant()
    };

    public static bool IsAllowedHotbarKey(Keys key)
    {
        if (key is Keys.None or Keys.Escape or Keys.Enter or Keys.Tab or Keys.Back or Keys.Delete
            or Keys.LeftShift or Keys.RightShift or Keys.LeftControl or Keys.RightControl
            or Keys.LeftAlt or Keys.RightAlt or Keys.LeftWindows or Keys.RightWindows
            or Keys.W or Keys.A or Keys.S or Keys.D or Keys.Q or Keys.E or Keys.Z or Keys.C
            or Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.K or Keys.F11)
        {
            return false;
        }
        return (key >= Keys.F1 && key <= Keys.F12)
            || (key >= Keys.D0 && key <= Keys.D9)
            || (key >= Keys.A && key <= Keys.Z)
            || (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            || key is Keys.Space or Keys.OemMinus or Keys.OemPlus;
    }

    public void RebuildDefaultHotbar()
    {
        Hotbar.Clear();
        var skills = Content.Skills.Values.Take(5).ToList();
        byte slot = 0;
        foreach (var sk in skills)
            Hotbar.Add(new HotbarSlotBinding(slot, HotbarSlotKind.Skill, sk.Id, GetDefaultHotbarKey(slot++)));

        string[] defaultConsumables = ["vital_elixir_flask", "ether_draught_flask", "frostfire_field_rune"];
        foreach (var itemTmpl in defaultConsumables)
        {
            if (slot < 8 && Content.Items.ContainsKey(itemTmpl))
                Hotbar.Add(new HotbarSlotBinding(slot, HotbarSlotKind.ItemTemplate, itemTmpl, GetDefaultHotbarKey(slot++)));
        }

        while (slot < 8)
            Hotbar.Add(new HotbarSlotBinding(slot, HotbarSlotKind.Empty, string.Empty, GetDefaultHotbarKey(slot++)));
    }

    public IReadOnlyList<TreeVariantDefinition> GetResolvedTreeVariants()
    {
        if (TreeState is null)
            return [];
        return SixPathTreeEngine.ResolveDeduplicatedVariantsForSync(
            TreeState.AssignedVariantIds,
            TreeState.TreeSeed,
            Content);
    }

    public IReadOnlyList<string> GetAllAvailableCastableSkillIds()
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sid in UnlockedTreeSkillIds)
        {
            if (Content.Skills.TryGetValue(sid, out var sk) && !sk.IsPassiveActivation && seen.Add(sid))
                list.Add(sid);
        }
        foreach (var sid in ActiveEquippedItemSkillIds)
        {
            if (Content.Skills.TryGetValue(sid, out var sk) && !sk.IsPassiveActivation && seen.Add(sid))
                list.Add(sid);
        }
        return list;
    }

    public UpdateHotbarIntentPacket SetHotbarSlotBinding(int slotIndex, HotbarSlotKind kind, string targetId)
    {
        EnsureHotbarSlotCapacity();
        if (slotIndex is >= 0 and < 8)
        {
            var cur = Hotbar[slotIndex];
            var key = cur.BoundKey == Keys.None ? GetDefaultHotbarKey(slotIndex) : cur.BoundKey;
            Hotbar[slotIndex] = new HotbarSlotBinding((byte)slotIndex, kind, kind == HotbarSlotKind.Empty ? string.Empty : targetId, key);
            _hasPersistedHotbarLoaded = true;
        }
        return BuildUpdateHotbarPacket();
    }

    public UpdateHotbarIntentPacket SetHotbarSlotKey(int slotIndex, Keys newKey)
    {
        EnsureHotbarSlotCapacity();
        if (slotIndex is >= 0 and < 8 && IsAllowedHotbarKey(newKey))
        {
            for (var i = 0; i < Hotbar.Count; i++)
            {
                if (i != slotIndex && Hotbar[i].BoundKey == newKey)
                    Hotbar[i] = Hotbar[i] with { BoundKey = Keys.None };
            }
            Hotbar[slotIndex] = Hotbar[slotIndex] with { BoundKey = newKey };
            _hasPersistedHotbarLoaded = true;
        }
        return BuildUpdateHotbarPacket();
    }

    public UpdateHotbarIntentPacket BuildUpdateHotbarPacket()
    {
        EnsureHotbarSlotCapacity();
        var entries = Hotbar
            .Select(h => new HotbarSlotWireEntry(h.SlotIndex, (byte)h.Kind, h.TargetId ?? string.Empty, (int)h.BoundKey))
            .ToList();
        return new UpdateHotbarIntentPacket(entries);
    }

    private void EnsureHotbarSlotCapacity()
    {
        while (Hotbar.Count < 8)
        {
            var idx = (byte)Hotbar.Count;
            Hotbar.Add(new HotbarSlotBinding(idx, HotbarSlotKind.Empty, string.Empty, GetDefaultHotbarKey(idx)));
        }
    }

    private void RefreshUnlockedTreeSkillsAndSyncHotbar()
    {
        UnlockedTreeSkillIds.Clear();
        if (TreeState is not null)
        {
            var allocSet = new HashSet<string>(TreeState.AllocatedNodeOrBridgeIds, StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var variant in GetResolvedTreeVariants())
            {
                foreach (var node in variant.Nodes)
                {
                    if (allocSet.Contains(node.NodeId) &&
                        !string.IsNullOrWhiteSpace(node.GrantedSkillId) &&
                        Content.Skills.ContainsKey(node.GrantedSkillId) &&
                        seen.Add(node.GrantedSkillId))
                    {
                        UnlockedTreeSkillIds.Add(node.GrantedSkillId);
                    }
                }
            }
        }

        SyncOwnedSkillsIntoHotbar();
    }

    private void SyncOwnedSkillsIntoHotbar()
    {
        var targetBar = ActiveOverrideSkillBar.Count > 0 && _savedHotbarBeforeOverride is not null
            ? _savedHotbarBeforeOverride
            : Hotbar;

        while (targetBar.Count < 8)
        {
            var idx = (byte)targetBar.Count;
            targetBar.Add(new HotbarSlotBinding(idx, HotbarSlotKind.Empty, string.Empty, GetDefaultHotbarKey(idx)));
        }

        var ownedTree = new HashSet<string>(UnlockedTreeSkillIds, StringComparer.Ordinal);
        var ownedItem = new HashSet<string>(ActiveEquippedItemSkillIds, StringComparer.Ordinal);

        // 1. Remove skills de árvore/item que o personagem não possui mais (ex.: após Respec ou desequipar item)
        for (var i = 0; i < targetBar.Count; i++)
        {
            var slot = targetBar[i];
            if (slot.Kind != HotbarSlotKind.Skill)
                continue;
            if (!Content.Skills.TryGetValue(slot.TargetId, out var sk))
            {
                targetBar[i] = slot with { Kind = HotbarSlotKind.Empty, TargetId = string.Empty };
                continue;
            }
            if (sk.Scope == SkillScope.Item && !ownedItem.Contains(sk.Id))
            {
                targetBar[i] = slot with { Kind = HotbarSlotKind.Empty, TargetId = string.Empty };
            }
            else if (sk.Scope == SkillScope.Tree && TreeState is not null && !ownedTree.Contains(sk.Id))
            {
                targetBar[i] = slot with { Kind = HotbarSlotKind.Empty, TargetId = string.Empty };
            }
        }

        // 2. Insere automaticamente skills recém-desbloqueadas (da árvore ou de itens equipados) nos primeiros slots vazios
        var alreadyBound = new HashSet<string>(
            targetBar.Where(s => s.Kind == HotbarSlotKind.Skill && !string.IsNullOrEmpty(s.TargetId)).Select(s => s.TargetId),
            StringComparer.Ordinal);

        foreach (var sid in GetAllAvailableCastableSkillIds())
        {
            if (alreadyBound.Contains(sid))
                continue;
            var freeIdx = targetBar.FindIndex(s => s.Kind == HotbarSlotKind.Empty);
            if (freeIdx < 0)
                break;
            var cur = targetBar[freeIdx];
            targetBar[freeIdx] = cur with { Kind = HotbarSlotKind.Skill, TargetId = sid };
            alreadyBound.Add(sid);
        }
    }

    public UpdateAutoCombatConfigIntentPacket ToggleAutoCombat()
    {
        AutoCombatConfig = AutoCombatConfig with { AutoCombatEnabled = !AutoCombatConfig.AutoCombatEnabled };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket ToggleAutoHpPotion()
    {
        AutoCombatConfig = AutoCombatConfig with { AutoHpPotionEnabled = !AutoCombatConfig.AutoHpPotionEnabled };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket ToggleAutoMpPotion()
    {
        AutoCombatConfig = AutoCombatConfig with { AutoMpPotionEnabled = !AutoCombatConfig.AutoMpPotionEnabled };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket ToggleAutoLoot()
    {
        AutoCombatConfig = AutoCombatConfig with { AutoLootEnabled = !AutoCombatConfig.AutoLootEnabled };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket ToggleAutoEquipBestItems()
    {
        AutoCombatConfig = AutoCombatConfig with { AutoEquipBestItemsEnabled = !AutoCombatConfig.AutoEquipBestItemsEnabled };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket ToggleAutoTargetNextEnemy()
    {
        AutoCombatConfig = AutoCombatConfig with { AutoTargetNextEnemyEnabled = !AutoCombatConfig.AutoTargetNextEnemyEnabled };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket ToggleLootRarityFilter()
    {
        var nextEnabled = !AutoCombatConfig.LootRarityFilterEnabled;
        var nextMask = AutoCombatConfig.IgnoredLootRarityMask;
        // Ao ligar pela primeira vez sem nenhuma raridade marcada, marca Comum por padrão para ter efeito imediato
        if (nextEnabled && nextMask == 0)
            nextMask = (byte)(1 << (int)ItemRarity.Common);
        AutoCombatConfig = AutoCombatConfig with
        {
            LootRarityFilterEnabled = nextEnabled,
            IgnoredLootRarityMask = nextMask
        };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket ToggleIgnoredLootRarity(ItemRarity rarity)
    {
        var bit = (byte)(1 << (int)rarity);
        var nextMask = (byte)((AutoCombatConfig.IgnoredLootRarityMask ^ bit) & 0x1F);
        // Ao marcar uma raridade para ignorar, liga o filtro automaticamente
        var nextEnabled = (nextMask & bit) != 0 ? true : AutoCombatConfig.LootRarityFilterEnabled;
        AutoCombatConfig = AutoCombatConfig with
        {
            LootRarityFilterEnabled = nextEnabled,
            IgnoredLootRarityMask = nextMask
        };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket AdjustHpPotionThreshold(int delta)
    {
        var next = (byte)Math.Clamp(AutoCombatConfig.HpPotionThresholdPercent + delta, 10, 99);
        AutoCombatConfig = AutoCombatConfig with { HpPotionThresholdPercent = next };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket AdjustMpPotionThreshold(int delta)
    {
        var next = (byte)Math.Clamp(AutoCombatConfig.MpPotionThresholdPercent + delta, 10, 99);
        AutoCombatConfig = AutoCombatConfig with { MpPotionThresholdPercent = next };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket AddAutoCombatSkill(string skillId)
    {
        var list = AutoCombatConfig.SkillPriorityOrder.ToList();
        if (!string.IsNullOrWhiteSpace(skillId) && !list.Contains(skillId, StringComparer.Ordinal))
            list.Add(skillId);
        AutoCombatConfig = AutoCombatConfig with { SkillPriorityOrder = list };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket RemoveAutoCombatSkill(string skillId)
    {
        var list = AutoCombatConfig.SkillPriorityOrder.Where(s => !string.Equals(s, skillId, StringComparison.Ordinal)).ToList();
        AutoCombatConfig = AutoCombatConfig with { SkillPriorityOrder = list };
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    public UpdateAutoCombatConfigIntentPacket MoveAutoCombatSkill(int index, int delta)
    {
        var list = AutoCombatConfig.SkillPriorityOrder.ToList();
        var target = index + delta;
        if (index >= 0 && index < list.Count && target >= 0 && target < list.Count)
        {
            (list[index], list[target]) = (list[target], list[index]);
            AutoCombatConfig = AutoCombatConfig with { SkillPriorityOrder = list };
        }
        return new UpdateAutoCombatConfigIntentPacket(AutoCombatConfig);
    }

    /// <summary>
    /// Meia-largura e meia-altura visíveis na viewport do jogador (atualizadas pelo cliente conforme resolução; padrão 15×11 => 7×5).
    /// TAB, Shift+TAB e Battle List exibem/navegam exclusivamente por entidades visíveis dentro desta área!
    /// </summary>
    public int VisibleViewportHalfCols { get; set; } = 7;
    public int VisibleViewportHalfRows { get; set; } = 5;

    public bool IsEntityVisibleOnScreen(ClientEntityView entity, ClientEntityView self) =>
        entity.LogicalPos.Z == self.LogicalPos.Z &&
        Math.Abs(entity.LogicalPos.X - self.LogicalPos.X) <= VisibleViewportHalfCols &&
        Math.Abs(entity.LogicalPos.Y - self.LogicalPos.Y) <= VisibleViewportHalfRows;

    /// <summary>
    /// TAB / Shift+TAB: navega exclusivamente pelos inimigos não-jogadores (monstros) vivos e VISÍVEIS na tela do jogador;
    /// TAB avança para o próximo alvo e Shift+TAB retorna ao alvo anterior (ciclando).
    /// </summary>
    public ulong SelectNearestNonPlayerEnemyTarget(bool reverse = false)
    {
        var self = Entities.GetValueOrDefault(SelfEntityId);
        if (self is null)
            return 0UL;

        var candidates = Entities.Values
            .Where(e => e.EntityId != SelfEntityId && e.OwnerEntityId != SelfEntityId && e.IsMonster && e.Hp > 0 && IsEntityVisibleOnScreen(e, self))
            .OrderBy(e => e.LogicalPos.ChebyshevDistance2D(self.LogicalPos))
            .ThenBy(e =>
            {
                long dx = e.LogicalPos.X - self.LogicalPos.X;
                long dy = e.LogicalPos.Y - self.LogicalPos.Y;
                return (dx * dx) + (dy * dy);
            })
            .ThenBy(e => e.EntityId)
            .ToList();

        if (candidates.Count == 0)
            return 0UL;

        var currentIdx = candidates.FindIndex(e => e.EntityId == LockedTargetId);
        ClientEntityView chosen;
        if (reverse)
        {
            chosen = currentIdx >= 0
                ? candidates[(currentIdx - 1 + candidates.Count) % candidates.Count]
                : candidates[^1];
        }
        else
        {
            chosen = currentIdx >= 0
                ? candidates[(currentIdx + 1) % candidates.Count]
                : candidates[0];
        }

        LockedTargetId = chosen.EntityId;
        return chosen.EntityId;
    }

    public void ArmCrosshairForSkill(string skillId)
    {
        ArmedCrosshairSkillId = skillId;
        ArmedCrosshairItemId = null;
    }

    public void ArmCrosshairForItem(string instanceOrTemplateId)
    {
        ArmedCrosshairItemId = instanceOrTemplateId;
        ArmedCrosshairSkillId = null;
    }

    public void CloseNpcShop() => ActiveNpcShop = null;

    public void CancelCrosshair()
    {
        ArmedCrosshairSkillId = null;
        ArmedCrosshairItemId = null;
    }

    /// <summary>
    /// Rastreia o tempo de hover sobre uma skill fora da Skill Tree (Hotbar, Combate Automático, etc.).
    /// Libera ActiveOutsideSkillTooltipId somente após 1.0 segundo contínuo sobre a mesma skill.
    /// </summary>
    public string? UpdateOutsideSkillHover(string? hoveredSkillId, double nowSec)
    {
        if (string.IsNullOrWhiteSpace(hoveredSkillId))
        {
            _hoveredOutsideSkillId = null;
            ActiveOutsideSkillTooltipId = null;
            return null;
        }

        if (!string.Equals(_hoveredOutsideSkillId, hoveredSkillId, StringComparison.Ordinal))
        {
            _hoveredOutsideSkillId = hoveredSkillId;
            _hoveredOutsideSkillSinceSec = nowSec;
            ActiveOutsideSkillTooltipId = null;
            return null;
        }

        if (nowSec - _hoveredOutsideSkillSinceSec >= SkillTooltipHoverDelaySec)
            ActiveOutsideSkillTooltipId = hoveredSkillId;

        return ActiveOutsideSkillTooltipId;
    }

    /// <summary>
    /// Rastreia o tempo de hover sobre um item (Mochila, Equipamentos, Loja de NPC, Hotbar ou Chão).
    /// Libera ActiveItemTooltipTarget após ItemTooltipHoverDelaySec contínuo sobre o mesmo item.
    /// </summary>
    public HoveredItemTooltipTarget? UpdateItemHover(HoveredItemTooltipTarget? hovered, double nowSec)
    {
        if (hovered is null || string.IsNullOrWhiteSpace(hovered.TemplateId))
        {
            _hoveredItemKey = null;
            ActiveItemTooltipTarget = null;
            return null;
        }

        var key = hovered.HoverKey;
        if (!string.Equals(_hoveredItemKey, key, StringComparison.Ordinal))
        {
            _hoveredItemKey = key;
            _hoveredItemSinceSec = nowSec;
            ActiveItemTooltipTarget = null;
            return null;
        }

        if (nowSec - _hoveredItemSinceSec >= ItemTooltipHoverDelaySec)
            ActiveItemTooltipTarget = hovered;

        return ActiveItemTooltipTarget;
    }

    public void ResetSession()
    {
        InWorld = false;
        SelfEntityId = 0;
        LockedTargetId = 0;
        Entities.Clear();
        Corpses.Clear();
        GroundItems.Clear();
        ActiveNpcShop = null;
        RedScreenAlertText = null;
        RedScreenAlertUntilSec = 0;
        UnlockedWaystones.Clear();
        WorldBanners.Clear();
        ReturnCapitalCooldownUntilSec = 0;
        PendingOpenWaystoneModal = false;
        ActiveRegionName = "Capital Aurelia";
        ActiveRegionLevelMin = 1;
        ActiveRegionLevelMax = 25;
        WorldSeed = 0;
        _hoveredOutsideSkillId = null;
        _hoveredOutsideSkillSinceSec = 0;
        ActiveOutsideSkillTooltipId = null;
        _hoveredItemKey = null;
        _hoveredItemSinceSec = 0;
        ActiveItemTooltipTarget = null;
        ExploredMinimap.Clear();
        EquippedSlots.Clear();
        BackpackItems.Clear();
        ActiveEquippedItemSkillIds.Clear();
        SkillCooldownUntilSec.Clear();
        ExhaustUntilSec.Clear();
        SecondaryMeters.Clear();
        ActiveOverrideSkillBar.Clear();
        IsSkillBarLockedByOverride = false;
        _savedHotbarBeforeOverride = null;
        _hasPersistedHotbarLoaded = false;
        TreeState = null;
        AttributesState = null;
        UnlockedTreeSkillIds.Clear();
        AutoCombatConfig = new AutoCombatConfigWireData(false, [], false, 65, false, 50);
        ActiveVfx.Clear();
        Projectiles.Clear();
        Splats.Clear();
        SpeechBubbles.Clear();
        ChatLines.Clear();
        IsTypingChat = false;
        ChatInputBuffer = string.Empty;
        _nextMoveDispatchAllowedSec = 0;
        _lastMoveDispatchAtSec = -10.0;
        _firstStepFromStandstillAtSec = -10.0;
        _isContinuousWalkPipelined = false;
        _consecutiveAutoHoldSteps = 0;
        _inFlightMoveSentAtSec.Clear();
        _bufferedNextDirection = null;
        CancelCrosshair();
        RebuildDefaultHotbar();
    }

    public void ApplyServerPacket(IWirePacket pkt, double nowSec)
    {
        switch (pkt)
        {
            case EnterWorldPacket enter:
                SelfEntityId = enter.SelfEntityId;
                InWorld = true;
                PushLog(2, $"Conectado ao mundo em ({enter.Position.X}, {enter.Position.Y}, Z={enter.Position.Z}).", new Color(140, 235, 165));
                break;

            case ViewportTilesPacket vp:
                ViewportTopLeft = vp.TopLeft;
                ViewportW = vp.Width;
                ViewportH = vp.Height;
                ViewportTiles = vp.Tiles;

                var idx = 0;
                for (var dy = 0; dy < vp.Height; dy++)
                {
                    for (var dx = 0; dx < vp.Width; dx++)
                    {
                        if (idx < vp.Tiles.Length)
                            ExploredMinimap[new TileCoord(vp.TopLeft.X + dx, vp.TopLeft.Y + dy, vp.TopLeft.Z)] = (TerrainTileKind)vp.Tiles[idx++];
                    }
                }
                break;

            case RichViewportTilesPacket rvp:
                RichViewportTopLeft = rvp.TopLeft;
                RichViewportW = rvp.Width;
                RichViewportH = rvp.Height;
                var cellCount = rvp.Width * rvp.Height;
                var unpacked = new RichTileCell[cellCount];
                for (var i = 0; i < cellCount; i++)
                {
                    var off = i * RichViewportTilesPacket.BytesPerCell;
                    if (off + 3 >= rvp.RichCells.Length)
                        break;
                    var g = (TerrainTileKind)rvp.RichCells[off];
                    var p = (TilePropKind)rvp.RichCells[off + 1];
                    var vl = rvp.RichCells[off + 2];
                    var packed = rvp.RichCells[off + 3];
                    var b = (BiomeKind)(packed & 0x0F);
                    var sem = TileSemanticFlags.None;
                    if ((packed & 0x10) != 0) sem |= TileSemanticFlags.RoofCovered;
                    if ((packed & 0x20) != 0) sem |= TileSemanticFlags.InsideStructure;
                    if ((packed & 0x40) != 0) sem |= TileSemanticFlags.MountainMassif;
                    unpacked[i] = new RichTileCell(g, b, p, vl, sem);
                }
                RichViewportTiles = unpacked;
                break;

            case EntitySpawnPacket sp:
                var changedSelfFloorOrTeleported = sp.EntityId == SelfEntityId &&
                    Entities.TryGetValue(SelfEntityId, out var prevSelf) &&
                    (prevSelf.LogicalPos.Z != sp.Position.Z || prevSelf.LogicalPos.ChebyshevDistance2D(sp.Position) > 3);
                Entities[sp.EntityId] = new ClientEntityView
                {
                    EntityId = sp.EntityId,
                    RawNameOrKey = sp.NameOrI18nKey,
                    IsMonster = sp.IsMonster,
                    LogicalPos = sp.Position,
                    StepFrom = sp.Position,
                    StepFromRenderPos = new Vector2(sp.Position.X, sp.Position.Y),
                    RenderPos = new Vector2(sp.Position.X, sp.Position.Y),
                    Facing = sp.Facing,
                    OutfitId = sp.OutfitOrSpriteId == 0 ? (ushort)128 : sp.OutfitOrSpriteId,
                    FootprintW = sp.FootprintW,
                    FootprintH = sp.FootprintH,
                    Hp = sp.Hp,
                    MaxHp = sp.MaxHp,
                    AggressorMark = sp.AggressorMark,
                    OwnerEntityId = sp.OwnerEntityId
                };
                if (changedSelfFloorOrTeleported)
                {
                    LockedTargetId = 0;
                    ActiveNpcShop = null;
                    ActiveVfx.Clear();
                    Projectiles.Clear();
                    Splats.Clear();
                    _inFlightMoveSentAtSec.Clear();
                    _bufferedNextDirection = null;
                    _consecutiveAutoHoldSteps = 0;
                    _isContinuousWalkPipelined = false;
                }
                break;

            case EntityDespawnPacket dsp:
                Entities.Remove(dsp.EntityId);
                if (LockedTargetId == dsp.EntityId)
                    LockedTargetId = 0;
                break;

            case EntityStepPacket step:
                if (Entities.TryGetValue(step.EntityId, out var mover))
                {
                    var isContinuousStep = mover.LogicalPos == step.From &&
                        Vector2.DistanceSquared(mover.RenderPos, new Vector2(step.From.X, step.From.Y)) <= 2.25f;
                    mover.StepFrom = step.From;
                    mover.StepFromRenderPos = isContinuousStep
                        ? mover.RenderPos
                        : new Vector2(step.From.X, step.From.Y);
                    mover.LogicalPos = step.To;
                    mover.Facing = step.Facing;
                    mover.StepElapsedSec = 0;
                    mover.StepTotalSec = Math.Max(0.05, step.StepDurationTicks * 0.05);
                    mover.WalkAnimHoldRemainingSec = 0.095;

                    if (step.EntityId == SelfEntityId)
                    {
                        var isDiag = Math.Abs(step.To.X - step.From.X) == 1 && Math.Abs(step.To.Y - step.From.Y) == 1;
                        _lastConfirmedOrthoStepSec = isDiag
                            ? Math.Max(0.08, (step.StepDurationTicks * 0.05) * 0.5)
                            : Math.Max(0.08, step.StepDurationTicks * 0.05);

                        while (_inFlightMoveSentAtSec.Count > 0 && nowSec - _inFlightMoveSentAtSec.Peek() > 0.6)
                            _inFlightMoveSentAtSec.Dequeue();

                        if (_inFlightMoveSentAtSec.Count > 0)
                        {
                            var sentAt = _inFlightMoveSentAtSec.Dequeue();
                            if (_inFlightMoveSentAtSec.Count == 0)
                            {
                                var rttSec = Math.Clamp(nowSec - sentAt, 0.0, 0.30);
                                var leadSec = Math.Max(0.055, rttSec + 0.030);
                                _nextMoveDispatchAllowedSec = nowSec + Math.Max(0.02, mover.StepTotalSec - leadSec);
                            }
                        }
                    }
                }
                break;

            case VitalsAndCooldownDeltaPacket vit:
                if (Entities.TryGetValue(vit.EntityId, out var vEnt))
                {
                    vEnt.Hp = vit.Hp;
                    vEnt.MaxHp = vit.MaxHp;
                }
                if (vit.EntityId == SelfEntityId)
                {
                    var prevRes = SelfResource;
                    SelfResource = vit.PrimaryResource;
                    SelfMaxResource = vit.MaxPrimaryResource;
                    if (vit.TriggeredExhaustGroupId == "healing" && vit.PrimaryResource > prevRes &&
                        Entities.TryGetValue(SelfEntityId, out var selfVitEnt))
                    {
                        Splats.Add(new FloatingSplatView(selfVitEnt.LogicalPos, $"+{vit.PrimaryResource - prevRes} MP", new Color(85, 205, 255), nowSec));
                    }
                    if (!string.IsNullOrEmpty(vit.TriggeredExhaustGroupId) && vit.ExhaustTicks > 0)
                        ExhaustUntilSec[vit.TriggeredExhaustGroupId] = nowSec + (vit.ExhaustTicks * 0.05);
                    if (!string.IsNullOrEmpty(vit.TriggeredSkillId) && vit.SkillCooldownTicks > 0)
                        SkillCooldownUntilSec[vit.TriggeredSkillId] = nowSec + (vit.SkillCooldownTicks * 0.05);
                    if (vit.GlobalCooldownTicks > 0)
                        GlobalCooldownUntilSec = nowSec + (vit.GlobalCooldownTicks * 0.05);
                }
                break;

            case CombatHitEventPacket hit:
                if (Entities.TryGetValue(hit.TargetEntityId, out var victim))
                {
                    victim.Hp = hit.TargetHpAfter;
                    victim.MaxHp = hit.TargetMaxHp;
                }
                var splatText = hit.IsHeal ? $"+{hit.Amount}" : (hit.IsCritical ? $"{hit.Amount}!" : $"{hit.Amount}");
                var splatColor = hit.IsHeal ? new Color(90, 245, 120) : (hit.IsCritical ? new Color(255, 215, 64) : new Color(255, 76, 76));
                Splats.Add(new FloatingSplatView(hit.TargetPos, splatText, splatColor, nowSec));
                break;

            case ProjectileSpawnPacket proj:
                Projectiles.Add(new ActiveProjectileView(proj.From, proj.To, proj.Visual, nowSec, Math.Max(0.10, proj.TravelTicks * 0.05)));
                break;

            case TileEffectVfxPacket vfx:
                ActiveVfx.Add(new ActiveVfxView(vfx.Visual, vfx.AffectedTiles, nowSec, Math.Max(0.25, vfx.DurationTicks * 0.05)));
                if (vfx.Visual.CameraShakePx > 0 && vfx.Visual.CameraShakeDurationMs > 0)
                {
                    _cameraShakeIntensityPx = Math.Max(_cameraShakeIntensityPx, vfx.Visual.CameraShakePx);
                    _cameraShakeRemainingSec = Math.Max(_cameraShakeRemainingSec, vfx.Visual.CameraShakeDurationMs / 1000.0);
                }
                break;

            case SkillCinematicVfxPacket cv:
                if (ActiveCinematicVfx.Count >= 96)
                    ActiveCinematicVfx.RemoveAt(0);
                ActiveCinematicVfx.Add(new ActiveCinematicVfxView(cv, nowSec, Math.Max(0.16, cv.DurationTicks * 0.05)));
                break;

            case ActiveDomainSyncPacket domSync:
                ActiveDomains.Clear();
                ActiveDomains.AddRange(domSync.Domains);
                break;

            case ActiveTetherSyncPacket tetherSync:
                ActiveTethers.Clear();
                ActiveTethers.AddRange(tetherSync.Tethers);
                break;

            case ActorAuraAndChannelSyncPacket auraSync:
                if (auraSync.EntityId == SelfEntityId)
                {
                    ActiveToggleSkillIds.Clear();
                    if (auraSync.ActiveToggleSkillIds is not null)
                    {
                        foreach (var tid in auraSync.ActiveToggleSkillIds)
                            ActiveToggleSkillIds.Add(tid);
                    }
                }
                if (string.IsNullOrEmpty(auraSync.ChannelSkillId) &&
                    auraSync.ActiveAuraAssetIds.Count == 0 &&
                    !auraSync.HasAfterimageTrail &&
                    !auraSync.HasInfinityBarrier &&
                    !auraSync.InZoneState)
                {
                    ActorAuras.Remove(auraSync.EntityId);
                    EntityAfterimages.Remove(auraSync.EntityId);
                }
                else
                {
                    ActorAuras[auraSync.EntityId] = new ClientActorAuraState(
                        auraSync.ChannelSkillId,
                        auraSync.ChannelProgress01,
                        auraSync.ChannelAssetId,
                        auraSync.ActiveAuraAssetIds,
                        auraSync.HasAfterimageTrail,
                        auraSync.HasInfinityBarrier,
                        auraSync.InZoneState);
                }
                break;

            case CinematicImpactEventPacket impact:
                if (impact.HitstopMs > 0)
                    HitstopUntilSec = Math.Max(HitstopUntilSec, nowSec + (impact.HitstopMs / 1000.0));
                if (impact.FlashMode != ScreenFlashMode.None && impact.FlashDurationMs > 0)
                {
                    ActiveScreenFlashMode = impact.FlashMode;
                    ActiveScreenFlashDurationSec = impact.FlashDurationMs / 1000.0;
                    ActiveScreenFlashUntilSec = nowSec + ActiveScreenFlashDurationSec;
                }
                if (impact.CameraShakePx > 0 && impact.CameraShakeDurationMs > 0)
                {
                    _cameraShakeIntensityPx = Math.Max(_cameraShakeIntensityPx, impact.CameraShakePx);
                    _cameraShakeRemainingSec = Math.Max(_cameraShakeRemainingSec, impact.CameraShakeDurationMs / 1000.0);
                }
                break;

            case ActorDiedPacket died:
                if (Entities.TryGetValue(died.EntityId, out var deadEnt))
                {
                    deadEnt.LogicalPos = died.RespawnPosition;
                    deadEnt.RenderPos = new Vector2(died.RespawnPosition.X, died.RespawnPosition.Y);
                    deadEnt.StepFromRenderPos = deadEnt.RenderPos;
                    deadEnt.StepTotalSec = 0;
                    deadEnt.WalkAnimHoldRemainingSec = 0;
                }
                if (died.EntityId == SelfEntityId)
                {
                    LockedTargetId = 0;
                    ActiveToggleSkillIds.Clear();
                    PushLog(2, $"Você caiu em combate para {ResolveDisplayName(died.KillerNameOrKey)} e retornou ao Templo.", new Color(255, 110, 110));
                }
                break;

            case ProgressDeltaPacket prog when prog.EntityId == SelfEntityId:
                SelfLevel = prog.Level;
                SelfXp = prog.Xp;
                SelfNextXp = prog.NextLevelXp;
                break;

            case InventorySyncPacket inv:
                Gold = inv.Gold;
                CurrentWeightOz = inv.CurrentWeightOz;
                MaxCapacityOz = Math.Max(1, inv.MaxCapacityOz);
                Stance = inv.Stance;
                Chase = inv.Chase;
                PartyId = inv.PartyId;
                EquippedSlots.Clear();
                BackpackItems.Clear();
                ActiveEquippedItemSkillIds.Clear();
                var activeItemSkillsSeen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var it in inv.Items)
                {
                    if (it.EquippedSlotCode.HasValue)
                    {
                        EquippedSlots[(EquipmentSlotKind)it.EquippedSlotCode.Value] = it;
                        if (it.RolledSkillIds is not null)
                        {
                            foreach (var sid in it.RolledSkillIds)
                            {
                                if (activeItemSkillsSeen.Add(sid))
                                    ActiveEquippedItemSkillIds.Add(sid);
                            }
                        }
                    }
                    else
                        BackpackItems.Add(it);
                }
                if (TreeState is not null || ActiveEquippedItemSkillIds.Count > 0)
                    SyncOwnedSkillsIntoHotbar();
                break;

            case CorpseSpawnPacket cs:
                Corpses[cs.CorpseId] = new ClientCorpseView(cs.CorpseId, cs.Position, cs.SpriteItemId, cs.OwnerNameOrKey, cs.GoldAmount, cs.ItemCount);
                break;

            case CorpseDespawnPacket cd:
                Corpses.Remove(cd.CorpseId);
                break;

            case GroundItemSpawnPacket gis:
                GroundItems[gis.GroundItemId] = new ClientGroundItemView(gis.GroundItemId, gis.Position, gis.TemplateId, gis.SpriteItemId, Math.Max(1, gis.Quantity));
                break;

            case GroundItemDespawnPacket gid:
                GroundItems.Remove(gid.GroundItemId);
                break;

            case NpcShopCatalogSyncPacket shopSync:
                ActiveNpcShop = shopSync;
                break;

            case SpeechBubblePacket spk:
                SpeechBubbles.RemoveAll(b => b.SpeakerEntityId == spk.SpeakerEntityId);
                SpeechBubbles.Add(new SpeechBubbleView(spk.SpeakerEntityId, spk.SpeakerName, spk.Origin, spk.Channel, spk.Text, nowSec));
                var tab = spk.Channel == 1 ? (byte)1 : (byte)0;
                var col = tab == 1 ? new Color(130, 225, 255) : new Color(255, 240, 150);
                PushLog(tab, $"{spk.SpeakerName}: {spk.Text}", col);
                break;

            case SystemLogMessagePacket sys:
                if (sys.Category == 3)
                {
                    RedScreenAlertText = sys.Message;
                    RedScreenAlertUntilSec = nowSec + 15.0;
                    PushLog(2, sys.Message, new Color(255, 72, 72));
                }
                else
                {
                    var sysTab = sys.Category == 2 ? (byte)1 : (byte)2;
                    PushLog(sysTab, sys.Message, sys.Category == 2 ? new Color(130, 225, 255) : new Color(165, 240, 175));
                }
                break;

            case PvpMarkChangedPacket pmk:
                if (Entities.TryGetValue(pmk.EntityId, out var markedEnt))
                    markedEnt.AggressorMark = pmk.AggressorMark;
                break;

            case SkillBarOverrideDeltaPacket sbo when sbo.EntityId == SelfEntityId:
                ActiveOverrideSkillBar.Clear();
                ActiveOverrideSkillBar.AddRange(sbo.ActiveSkillIds);
                IsSkillBarLockedByOverride = sbo.LockedUntilCondition;
                if (ActiveOverrideSkillBar.Count > 0)
                {
                    _savedHotbarBeforeOverride ??= Hotbar.ToList();
                    var preservedItems = _savedHotbarBeforeOverride.Where(h => h.Kind == HotbarSlotKind.ItemTemplate).ToList();
                    Hotbar.Clear();
                    byte idxSlot = 0;
                    foreach (var sid in ActiveOverrideSkillBar.Take(5))
                        Hotbar.Add(new HotbarSlotBinding(idxSlot, HotbarSlotKind.Skill, sid, GetDefaultHotbarKey(idxSlot++)));
                    foreach (var itemSlot in preservedItems)
                    {
                        if (idxSlot < 8)
                            Hotbar.Add(itemSlot with { SlotIndex = idxSlot, BoundKey = GetDefaultHotbarKey(idxSlot++) });
                    }
                    EnsureHotbarSlotCapacity();
                }
                else if (_savedHotbarBeforeOverride is not null)
                {
                    Hotbar.Clear();
                    Hotbar.AddRange(_savedHotbarBeforeOverride);
                    _savedHotbarBeforeOverride = null;
                    SyncOwnedSkillsIntoHotbar();
                }
                else if (!_hasPersistedHotbarLoaded)
                {
                    RebuildDefaultHotbar();
                    SyncOwnedSkillsIntoHotbar();
                }
                break;

            case CharacterTreeSyncPacket treeSync:
                TreeState = treeSync;
                RefreshUnlockedTreeSkillsAndSyncHotbar();
                break;

            case CharacterAttributesSyncPacket attrSync:
                AttributesState = attrSync;
                break;

            case CharacterHotbarSyncPacket hotbarSync:
                if (hotbarSync.Slots.Count > 0)
                {
                    _hasPersistedHotbarLoaded = true;
                    var target = ActiveOverrideSkillBar.Count > 0 && _savedHotbarBeforeOverride is not null
                        ? _savedHotbarBeforeOverride
                        : Hotbar;
                    target.Clear();
                    for (byte i = 0; i < 8; i++)
                    {
                        var wire = hotbarSync.Slots.FirstOrDefault(s => s.SlotIndex == i);
                        if (wire is not null)
                        {
                            var kind = Enum.IsDefined((HotbarSlotKind)wire.Kind) ? (HotbarSlotKind)wire.Kind : HotbarSlotKind.Empty;
                            var targetId = wire.TargetId ?? string.Empty;
                            if (kind == HotbarSlotKind.Skill &&
                                Content.Skills.TryGetValue(targetId, out var hbSkill) &&
                                hbSkill.IsPassiveActivation)
                            {
                                kind = HotbarSlotKind.Empty;
                                targetId = string.Empty;
                            }
                            var key = Enum.IsDefined((Keys)wire.KeyCode) ? (Keys)wire.KeyCode : GetDefaultHotbarKey(i);
                            target.Add(new HotbarSlotBinding(i, kind, targetId, key));
                        }
                        else
                        {
                            target.Add(new HotbarSlotBinding(i, HotbarSlotKind.Empty, string.Empty, GetDefaultHotbarKey(i)));
                        }
                    }
                    SyncOwnedSkillsIntoHotbar();
                }
                break;

            case AutoCombatConfigSyncPacket autoSync:
                AutoCombatConfig = autoSync.Config;
                break;

            case TargetLockSyncPacket lockSync:
                LockedTargetId = lockSync.TargetEntityId;
                break;

            case ActorActiveEffectsSyncPacket effSync:
                ActiveEffects.Clear();
                foreach (var e in effSync.Effects)
                {
                    var expiresAt = e.TotalDurationMs > 0 ? nowSec + (e.RemainingMs / 1000.0) : 0.0;
                    ActiveEffects.Add(new ClientActiveEffectView(e, nowSec, expiresAt));
                }
                if (effSync.LiveStats is not null)
                {
                    LiveStats.Clear();
                    LiveStats.AddRange(effSync.LiveStats);
                }
                break;

            case ActorSpecialKitSyncPacket kitSync:
                CopiedSkillIds.Clear();
                CopiedSkillIds.AddRange(kitSync.CopiedSkillIds);
                SelectedTenShadowIndex = kitSync.SelectedTenShadowIndex;
                CapturedSpirits.Clear();
                CapturedSpirits.AddRange(kitSync.CapturedSpirits);
                PoraoRelics.Clear();
                if (kitSync.PoraoRelics is not null)
                    PoraoRelics.AddRange(kitSync.PoraoRelics);
                ActivePoraoFamiliars.Clear();
                if (kitSync.ActivePoraoFamiliars is not null)
                    ActivePoraoFamiliars.AddRange(kitSync.ActivePoraoFamiliars);
                HolyMantleShieldUp = kitSync.HolyMantleShieldUp;
                SelectedPoraoSlotIndex = kitSync.SelectedPoraoSlotIndex;
                PoraoNextReplaceSlotIndex = kitSync.PoraoNextReplaceSlotIndex;
                NextPoraoRelicMs = kitSync.NextPoraoRelicMs;
                PoraoGeneratorActive = kitSync.PoraoGeneratorActive;
                PoraoActiveTransformations = kitSync.PoraoActiveTransformations ?? string.Empty;
                break;

            case PhysicsWorldEntitiesSyncPacket phys:
            {
                var seen = new HashSet<uint>(phys.Projectiles.Count);
                for (var i = 0; i < phys.Projectiles.Count; i++)
                {
                    var pr = phys.Projectiles[i];
                    seen.Add(pr.ProjId);
                    var curPos = new Vector2(pr.X, pr.Y);
                    if (LivePhysicsProjectiles.TryGetValue(pr.ProjId, out var existing))
                    {
                        existing.PrevPos = PoraoPhysicsRenderer.ComputeInterpolatedPos(existing, nowSec);
                        existing.CurPos = curPos;
                        existing.VisualKind = (PoraoPhysicsVisualKind)pr.VisualKind;
                        existing.Z = pr.Z;
                        existing.Vx = pr.Vx;
                        existing.Vy = pr.Vy;
                        existing.Scale = pr.Scale;
                        existing.ColorRgba = pr.ColorRgba;
                        existing.Flags = pr.Flags;
                        existing.LastSyncSec = nowSec;
                    }
                    else
                    {
                        LivePhysicsProjectiles[pr.ProjId] = new ClientPhysicsProjectileView
                        {
                            ProjId = pr.ProjId,
                            VisualKind = (PoraoPhysicsVisualKind)pr.VisualKind,
                            PrevPos = curPos,
                            CurPos = curPos,
                            Z = pr.Z,
                            Vx = pr.Vx,
                            Vy = pr.Vy,
                            Scale = pr.Scale,
                            ColorRgba = pr.ColorRgba,
                            Flags = pr.Flags,
                            LastSyncSec = nowSec
                        };
                    }
                }
                if (LivePhysicsProjectiles.Count > seen.Count)
                {
                    var toRemove = new List<uint>();
                    foreach (var k in LivePhysicsProjectiles.Keys)
                        if (!seen.Contains(k)) toRemove.Add(k);
                    foreach (var k in toRemove) LivePhysicsProjectiles.Remove(k);
                }
                LiveGroundCreeps.Clear();
                LiveGroundCreeps.AddRange(phys.Creeps);
                break;
            }

            case SecondaryMetersDeltaPacket smd when smd.EntityId == SelfEntityId:
                foreach (var m in smd.Meters)
                    SecondaryMeters[m.MeterId] = m;
                break;

            case WaystoneListSyncPacket wsList:
                WorldSeed = wsList.WorldSeed;
                if (!string.IsNullOrWhiteSpace(wsList.ActiveRegionName))
                    ActiveRegionName = wsList.ActiveRegionName;
                ReturnCapitalCooldownUntilSec = wsList.ReturnCapitalCooldownSec > 0
                    ? nowSec + wsList.ReturnCapitalCooldownSec
                    : 0;
                UnlockedWaystones.Clear();
                UnlockedWaystones.AddRange(wsList.UnlockedWaystones);
                if (wsList.OpenModalNow)
                    PendingOpenWaystoneModal = true;
                break;

            case WorldLandmarksSyncPacket lm:
                WorldSeed = lm.WorldSeed;
                if (!string.IsNullOrWhiteSpace(lm.ActiveRegionName))
                    ActiveRegionName = lm.ActiveRegionName;
                ActiveRegionLevelMin = lm.ActiveRegionLevelMin;
                ActiveRegionLevelMax = lm.ActiveRegionLevelMax;
                WorldBanners.Clear();
                WorldBanners.AddRange(lm.Banners);
                break;

            case ArchonWorldStateSyncPacket archon:
                ArchonState = archon;
                break;

            case PerceptualProjectionDeltaPacket ppd:
                if (ppd.PredictedOrSpoofedTiles.Count > 0)
                {
                    var previewSpec = new SkillVisualSpec(ProceduralVfxArchetype.RunicSeal, "#00E5FF", "#006064", "#FFFFFF", 77701, 4, 0.9f);
                    ActiveVfx.Add(new ActiveVfxView(previewSpec, ppd.PredictedOrSpoofedTiles, nowSec, Math.Max(0.20, ppd.DurationTicks * 0.05)));
                }
                break;
        }
    }

    public void TickAnimations(double nowSec, double dt)
    {
        foreach (var e in Entities.Values)
        {
            if (e.StepTotalSec > 0)
            {
                e.StepElapsedSec = Math.Min(e.StepTotalSec, e.StepElapsedSec + dt);
                var t = (float)(e.StepElapsedSec / e.StepTotalSec);
                e.RenderPos = Vector2.Lerp(e.StepFromRenderPos, new Vector2(e.LogicalPos.X, e.LogicalPos.Y), t);
                e.WalkAnimHoldRemainingSec = 0.095;
                if (e.StepElapsedSec >= e.StepTotalSec)
                {
                    e.StepTotalSec = 0;
                    e.RenderPos = new Vector2(e.LogicalPos.X, e.LogicalPos.Y);
                }
            }
            else
            {
                e.RenderPos = new Vector2(e.LogicalPos.X, e.LogicalPos.Y);
                if (e.WalkAnimHoldRemainingSec > 0)
                    e.WalkAnimHoldRemainingSec = Math.Max(0, e.WalkAnimHoldRemainingSec - dt);
            }
        }

        ActiveVfx.RemoveAll(v => nowSec - v.SpawnTimeSec >= v.DurationSec);
        ActiveCinematicVfx.RemoveAll(v => nowSec - v.SpawnTimeSec >= v.DurationSec);
        Projectiles.RemoveAll(p => nowSec - p.SpawnTimeSec >= p.DurationSec);
        Splats.RemoveAll(s => nowSec - s.SpawnTimeSec >= 1.15);
        SpeechBubbles.RemoveAll(b => nowSec - b.SpawnTimeSec >= 3.50);

        if (nowSec - _lastAfterimageSampleSec >= 0.045)
        {
            _lastAfterimageSampleSec = nowSec;
            foreach (var (eid, aura) in ActorAuras)
            {
                if (!aura.HasAfterimageTrail || !Entities.TryGetValue(eid, out var ent))
                    continue;
                if (!EntityAfterimages.TryGetValue(eid, out var list))
                {
                    list = [];
                    EntityAfterimages[eid] = list;
                }
                list.Add(new EntityAfterimageSample(ent.RenderPos, ent.Facing, nowSec));
                if (list.Count > 7)
                    list.RemoveAt(0);
            }
            foreach (var list in EntityAfterimages.Values)
                list.RemoveAll(s => nowSec - s.TimestampSec > 0.36);
        }

        if (_cameraShakeRemainingSec > 0)
        {
            _cameraShakeRemainingSec = Math.Max(0, _cameraShakeRemainingSec - dt);
            var phase = (float)(nowSec * 48.0);
            CameraShakeOffsetPx = _cameraShakeRemainingSec > 0
                ? new Vector2(MathF.Sin(phase) * _cameraShakeIntensityPx, MathF.Cos(phase * 1.3f) * _cameraShakeIntensityPx)
                : Vector2.Zero;
            if (_cameraShakeRemainingSec <= 0)
                _cameraShakeIntensityPx = 0;
        }
    }

    /// <summary>
    /// Input Buffering / Pipelining:
    /// - Se a janela estiver aberta, despacha MoveStepIntentPacket imediatamente e atualiza Facing visual;
    /// - Somente um NOVO toque de tecla (isFreshKeyPress = true) durante o passo armazena 1 próximo passo no buffer
    ///   (ex.: virar esquina ou dar toque duplo), evitando que um toque simples de 1 SQM ande 2 SQMs ao soltar a tecla;
    /// - Segurar a tecla continuamente (isFreshKeyPress = false) continua despachando sem travadas assim que a janela abre.
    /// </summary>
    public MoveStepIntentPacket? RequestOrPumpBufferedMove(
        GridDirection? currentlyHeldOrTappedDir,
        double nowSec,
        bool isFreshKeyPress = true)
    {
        if (currentlyHeldOrTappedDir.HasValue && isFreshKeyPress)
            _bufferedNextDirection = currentlyHeldOrTappedDir.Value;

        if (!currentlyHeldOrTappedDir.HasValue)
            _consecutiveAutoHoldSteps = 0;

        if (!_bufferedNextDirection.HasValue && !currentlyHeldOrTappedDir.HasValue)
        {
            if (_isContinuousWalkPipelined && nowSec - _lastMoveDispatchAtSec > _lastConfirmedOrthoStepSec + 0.08)
            {
                _isContinuousWalkPipelined = false;
                _consecutiveAutoHoldSteps = 0;
            }
            return null;
        }

        if (nowSec < _nextMoveDispatchAllowedSec)
            return null;

        // Ao sair do repouso segurando a mesma tecla (sem novo toque), exige uma folga mínima de toque-vs-segurar (~155ms)
        // para que um toque normal de 1 SQM (60–145ms) nunca dispare um 2º passo acidental antes da tecla ser solta.
        if (!_bufferedNextDirection.HasValue && !isFreshKeyPress && _consecutiveAutoHoldSteps == 0)
        {
            var tapVsHoldGuardSec = Math.Min(0.155, _lastConfirmedOrthoStepSec * 0.85);
            if (nowSec - _firstStepFromStandstillAtSec < tapVsHoldGuardSec)
                return null;
        }

        var isAutoHold = !_bufferedNextDirection.HasValue && !isFreshKeyPress;
        var dir = (_bufferedNextDirection ?? currentlyHeldOrTappedDir)!.Value;
        _bufferedNextDirection = null;

        if (Entities.TryGetValue(SelfEntityId, out var self))
            self.Facing = dir.ToCardinalFacing(self.Facing);

        var expectedStepSec = dir.IsDiagonal() ? _lastConfirmedOrthoStepSec * 2.0 : _lastConfirmedOrthoStepSec;
        var cadenceSec = _isContinuousWalkPipelined
            ? Math.Max(0.085, expectedStepSec)
            : Math.Max(0.085, expectedStepSec - LatencyPipelineLookaheadSec);

        if (!_isContinuousWalkPipelined)
        {
            _firstStepFromStandstillAtSec = nowSec;
            _consecutiveAutoHoldSteps = 0;
        }
        else if (isAutoHold)
        {
            _consecutiveAutoHoldSteps++;
        }

        _isContinuousWalkPipelined = true;
        _lastMoveDispatchAtSec = nowSec;
        _nextMoveDispatchAllowedSec = nowSec + cadenceSec;
        while (_inFlightMoveSentAtSec.Count >= 4)
            _inFlightMoveSentAtSec.Dequeue();
        _inFlightMoveSentAtSec.Enqueue(nowSec);

        return new MoveStepIntentPacket(dir, ++_moveSeq);
    }

    public IWirePacket? TriggerSkillById(string skillId, bool preferCrosshairOnTileItems)
    {
        if (string.IsNullOrWhiteSpace(skillId) || !Content.Skills.TryGetValue(skillId, out var sk))
            return null;

        var self = Entities.GetValueOrDefault(SelfEntityId);
        var facing = self?.Facing ?? GridDirection.South;
        TileCoord? targetTile = self?.LogicalPos;
        if (LockedTargetId != 0 && Entities.TryGetValue(LockedTargetId, out var tEnt))
        {
            targetTile = tEnt.LogicalPos;
            if (self is not null)
                facing = GridDirectionExtensions.FromVector(tEnt.LogicalPos.X - self.LogicalPos.X, tEnt.LogicalPos.Y - self.LogicalPos.Y, facing);
        }

        if (preferCrosshairOnTileItems && sk.Targeting is SpatialTargetingMode.CrosshairTileMask or SpatialTargetingMode.GroundTrap && LockedTargetId == 0)
        {
            ArmCrosshairForSkill(sk.Id);
            return null;
        }

        CancelCrosshair();
        return new UseSkillIntentPacket(sk.Id, facing, LockedTargetId, targetTile);
    }

    /// <summary>
    /// Aciona um slot da Hotbar (por tecla 1..8/F1..F8 ou por clique).
    /// Se exigir mira em tile e não houver alvo travado (ou clique explícito de mira), pode armar Crosshair ou disparar no alvo atual.
    /// </summary>
    public IWirePacket? TriggerHotbarSlot(int slotIndex, bool preferCrosshairOnTileItems)
    {
        if (slotIndex < 0 || slotIndex >= Hotbar.Count)
            return null;

        var binding = Hotbar[slotIndex];
        if (binding.Kind == HotbarSlotKind.Empty || string.IsNullOrWhiteSpace(binding.TargetId))
            return null;

        if (binding.Kind == HotbarSlotKind.Skill)
            return TriggerSkillById(binding.TargetId, preferCrosshairOnTileItems);

        var self = Entities.GetValueOrDefault(SelfEntityId);
        TileCoord? targetTile = LockedTargetId != 0 && Entities.TryGetValue(LockedTargetId, out var tEnt)
            ? tEnt.LogicalPos
            : self?.LogicalPos;

        if (!Content.Items.TryGetValue(binding.TargetId, out var tmpl))
            return null;

        if (preferCrosshairOnTileItems && tmpl.UsageTarget == ItemUsageTargetKind.TargetTile && LockedTargetId == 0)
        {
            ArmCrosshairForItem(tmpl.Id);
            return null;
        }

        CancelCrosshair();
        var isPureHealConsumable = string.IsNullOrWhiteSpace(tmpl.GrantedSkillId) && (tmpl.RestoreHpAmount > 0 || tmpl.RestoreResourceAmount > 0);
        var lockedIsMonster = LockedTargetId != 0 && Entities.TryGetValue(LockedTargetId, out var lt) && lt.IsMonster;
        var itemTargetId = (tmpl.UsageTarget == ItemUsageTargetKind.Self || (isPureHealConsumable && (LockedTargetId == 0 || lockedIsMonster)))
            ? SelfEntityId
            : LockedTargetId;
        return new UseItemIntentPacket(tmpl.Id, itemTargetId, targetTile);
    }

    /// <summary>
    /// Resolve um clique com o Crosshair armado sobre um tile ou entidade específica (próprio personagem, alvo ou tile).
    /// </summary>
    public IWirePacket? ResolveArmedCrosshairClick(TileCoord clickedTile, ulong? clickedEntityId)
    {
        var self = Entities.GetValueOrDefault(SelfEntityId);
        var facing = self is not null
            ? GridDirectionExtensions.FromVector(clickedTile.X - self.LogicalPos.X, clickedTile.Y - self.LogicalPos.Y, self.Facing)
            : GridDirection.South;

        if (ArmedCrosshairSkillId is not null)
        {
            var skId = ArmedCrosshairSkillId;
            CancelCrosshair();
            return new UseSkillIntentPacket(skId, facing, clickedEntityId ?? LockedTargetId, clickedTile);
        }

        if (ArmedCrosshairItemId is not null)
        {
            var itemId = ArmedCrosshairItemId;
            CancelCrosshair();
            return new UseItemIntentPacket(itemId, clickedEntityId ?? 0UL, clickedTile);
        }

        return null;
    }

    /// <summary>
    /// Processa envio da barra de Chat (suportando comandos /party invite, /party accept, /party leave e canais Local/Party).
    /// </summary>
    public IWirePacket? SubmitChatLine(string rawInput)
    {
        var trimmed = rawInput.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;

        if (trimmed.StartsWith("/party ", StringComparison.OrdinalIgnoreCase))
        {
            var parts = trimmed.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3 && parts[1].Equals("invite", StringComparison.OrdinalIgnoreCase))
                return new PartyActionIntentPacket(PartyActionKind.Invite, parts[2]);
            if (parts.Length >= 2 && parts[1].Equals("accept", StringComparison.OrdinalIgnoreCase))
                return new PartyActionIntentPacket(PartyActionKind.Accept, parts.Length >= 3 ? parts[2] : string.Empty);
            if (parts.Length >= 2 && parts[1].Equals("leave", StringComparison.OrdinalIgnoreCase))
                return new PartyActionIntentPacket(PartyActionKind.Leave, string.Empty);
        }

        var channel = ActiveChatTab == 1 ? (byte)1 : (byte)0;
        return new SayChatIntentPacket(channel, trimmed, null);
    }

    public List<ClientEntityView> GetBattleListEntities()
    {
        var self = Entities.GetValueOrDefault(SelfEntityId);
        if (self is null)
            return [];

        return Entities.Values
            .Where(e => e.EntityId != SelfEntityId && e.OwnerEntityId != SelfEntityId && IsEntityVisibleOnScreen(e, self))
            .OrderBy(e => e.LogicalPos.ChebyshevDistance2D(self.LogicalPos))
            .ThenBy(e => e.EntityId)
            .ToList();
    }

    public ClientCorpseView? FindNearestLootableCorpse()
    {
        var self = Entities.GetValueOrDefault(SelfEntityId);
        if (self is null)
            return null;

        return Corpses.Values
            .Where(c => c.Position.Z == self.LogicalPos.Z && c.Position.ChebyshevDistance2D(self.LogicalPos) <= 1)
            .OrderBy(c => c.Position.ChebyshevDistance2D(self.LogicalPos))
            .FirstOrDefault();
    }

    public bool TryLookupClientRichCell(int worldX, int worldY, sbyte worldZ, out RichTileCell cell)
    {
        var rx = worldX - RichViewportTopLeft.X;
        var ry = worldY - RichViewportTopLeft.Y;
        if (RichViewportTiles.Length > 0 && worldZ == RichViewportTopLeft.Z && rx >= 0 && ry >= 0 && rx < RichViewportW && ry < RichViewportH)
        {
            var idx = (ry * RichViewportW) + rx;
            if (idx >= 0 && idx < RichViewportTiles.Length)
            {
                cell = RichViewportTiles[idx];
                return true;
            }
        }
        cell = new RichTileCell(LookupClientTerrain(worldX, worldY, worldZ), BiomeKind.Fields, TilePropKind.None,
            RichTileCell.PackVariantAndLight(AutotileBorderResolver.PickNonRepeatingGroundVariant(worldX, worldY), 0));
        return false;
    }

    public static bool IsInteractiveWorldCell(RichTileCell cell) =>
        cell.Ground is TerrainTileKind.ClosedDoor or TerrainTileKind.OpenDoor or TerrainTileKind.RopeSpotUp or TerrainTileKind.CaveHoleDown ||
        cell.Prop is TilePropKind.TreasureChest or TilePropKind.LeverOff or TilePropKind.LeverOn or TilePropKind.BoatHull
            or TilePropKind.DungeonShortcutPortal or TilePropKind.ShovelMound or TilePropKind.SewerGrateDown or TilePropKind.LadderUp
            or TilePropKind.Waystone;

    public TerrainTileKind LookupClientTerrain(int worldX, int worldY, sbyte worldZ)
    {
        var rx = worldX - ViewportTopLeft.X;
        var ry = worldY - ViewportTopLeft.Y;
        if (worldZ == ViewportTopLeft.Z && rx >= 0 && ry >= 0 && rx < ViewportW && ry < ViewportH)
        {
            var idx = (ry * ViewportW) + rx;
            if (idx >= 0 && idx < ViewportTiles.Length)
                return (TerrainTileKind)ViewportTiles[idx];
        }

        return ExploredMinimap.TryGetValue(new TileCoord(worldX, worldY, worldZ), out var mem)
            ? mem
            : TerrainTileKind.Grass;
    }

    public string ResolveDisplayName(string rawOrKey) =>
        Content.Glossary.ContainsKey(rawOrKey) ? Content.Glossary.Resolve(rawOrKey) : rawOrKey;

    private void PushLog(byte tab, string text, Color color)
    {
        ChatLines.Add(new ChatLogLine(tab, text, color));
        if (ChatLines.Count > 80)
            ChatLines.RemoveAt(0);
    }
}
