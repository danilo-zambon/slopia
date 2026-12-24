using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Slopia.Contracts;

namespace Slopia.Content;

/// <summary>
/// Os 16 blocos fundamentais aprovados na Fase 1 (12 Peças Básicas Combináveis P01..P12 + 4 Subsistemas Irredutíveis S01..S04).
/// Todos já previstos desde a Onda 1 no schema declarativo para que nenhuma skill exija código específico por personagem.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ComposablePieceKind : byte
{
    P01_TriggerAndGate = 1,
    P02_KinematicsAndBodyGeometry = 2,
    P03_VitalitySacrificeAndMeters = 3,
    P04_MarkAccrualAndDelayedPayload = 4,
    P05_ForceGravityAndTraversal = 5,
    P06_InterceptorNullifierAndAdaptation = 6,
    P07_LoadoutFormAndBodyOverride = 7,
    P08_AutonomousEntityAndArmy = 8,
    P09_SkillSlotMutatorAndComboFusion = 9,
    P10_ServerRollContractAndRuleDomain = 10,
    P11_ControllerOverrideAndFormChain = 11,
    P12_ProgressionEvolutionAndCap = 12,
    S01_TemporalClockAndRewind = 13,
    S02_TopologicalLinkAndPocket = 14,
    S03_PerObserverPerceptualFilter = 15,
    S04_ReactiveAndDestructibleTerrain = 16
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GazeConditionMode : byte
{
    None = 0,
    CasterLookingAtTarget = 1,
    TargetLookingAtCaster = 2,
    MutualEyeContact = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EnvironmentStateRequirement : byte
{
    Any = 0,
    Daytime = 1,
    Nighttime = 2,
    RainingOrWet = 3,
    StandingOnShadow = 4,
    StandingOnIce = 5,
    StandingOnWater = 6
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PartyRoleKind : byte
{
    Any = 0,
    Vanguard = 1,
    LightBearer = 2,
    Scout = 3,
    WaveController = 4,
    SpearBearer = 5
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum VitalityPieceOpKind : byte
{
    LayeredDamage = 0,
    PeriodicRegenWithCost = 1,
    EnergyArmorLayer = 2,
    BankedHealReservoir = 3,
    SacrificeCost = 4,
    CustomOrBipolarMeterDelta = 5,
    IntensityPercentageOutput = 6,
    RedistributeOffenseDefense = 7,
    FixedWeaknessPassive = 8,
    CollectiveChargeReservoir = 9,
    ExtractEssenceToReservoir = 10
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SacrificeResourceKind : byte
{
    None = 0,
    CurrentHpPercent = 1,
    TempMaxHpPercent = 2,
    StatPenalty = 3,
    RemainingFormDurationMs = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MarkAnchorKind : byte
{
    Actor = 0,
    Tile = 1,
    DroppedProjectile = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MarkDetonationKind : byte
{
    OnConsumeCast = 0,
    TimedDelay = 1,
    RemoteCommand = 2,
    ThresholdCompoundBankruptcy = 3,
    RepeatedFlankExecution = 4,
    PersistentWorldCurse = 5
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ForceAndTraversalOpKind : byte
{
    ImpulseVector = 0,
    TeleportToMark = 1,
    AtomicSwapPositions = 2,
    TelekineticHoldAndThrow = 3,
    DirectionalGravityZone = 4,
    GrantTraversalOrPermeation = 5
}

[Flags]
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TraversalModeFlags : byte
{
    None = 0,
    WaterWalk = 1 << 0,
    HoverZeroFriction = 1 << 1,
    FloorLeapTransition = 1 << 2,
    ShadowGlide = 1 << 3,
    SolidPermeation = 1 << 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum InterceptorModeKind : byte
{
    SpatialApproachBarrier = 0,
    ReactiveAutoGuard = 1,
    ElementalIntangibility = 2,
    DefenseAndSoulPenetration = 3,
    PerceptionRuleSever = 4,
    PowerNullification = 5,
    ReflectProjectile = 6,
    RedirectDamageToLinked = 7,
    SharedVitalityLink = 8,
    DisarmEquipmentSlot = 9,
    SealTargetOrSkill = 10,
    PreventDeathAndRevive = 11,
    ConditionalDualMortality = 12,
    ProgressiveAdaptation = 13,
    MutualDamageToCounterLedger = 14,
    InvertIncomingHealToDamage = 15
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OverrideTargetScope : byte
{
    Self = 0,
    Target = 1,
    MutualBodyAndBarSwap = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AutonomousEntityArchetype : byte
{
    StandardSummon = 0,
    RitualSubjugationTrial = 1,
    CorpseExtractedArmy = 2,
    ResourceSplitClone = 3,
    TetheredSpirit = 4,
    OrbitalConstruct = 5,
    CreatedMatterOrLife = 6,
    AnimatedWorldObject = 7,
    AutonomousPursuer = 8
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SkillSlotMutationMode : byte
{
    CopyObservedOrSurvived = 0,
    StealToVaultAndOptionalGrant = 1,
    DevourProjectileOrCorpseTrait = 2,
    ChantVariantAlteration = 3,
    AmplifyAllyNextCast = 4,
    CombinedTechniqueFusion = 5
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RollModifierMode : byte
{
    None = 0,
    PreviewNextOutcome = 1,
    ExcludePreviousOutcome = 2,
    BiasEmergencyWeight = 3,
    RerollAllyFatalOutcome = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ActorControlOverrideMode : byte
{
    PuppeteerTarget = 0,
    InvertDirectionalControls = 1,
    LossOfControlBerserkAi = 2,
    AutonomousTacticalAi = 3,
    SequentialFormChain = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TemporalOperationMode : byte
{
    TimeStopBubble = 0,
    RewindSnapshot = 1,
    SkippedTimeSegment = 2,
    UndoEnemyActionToZero = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TopologicalLinkMode : byte
{
    BidirectionalPortalPair = 0,
    PocketDimensionSubspace = 1,
    ElasticTetherOrThread = 2,
    CompressedCaptureCapsule = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PerceptualFilterMode : byte
{
    TrueStealth = 0,
    SuppressPowerSignature = 1,
    DetectIntentEnergyOrSound = 2,
    DeepTargetAnalysis = 3,
    FutureSightTelegraph = 4,
    SensoryIllusionProjection = 5,
    SensoryDeprivation = 6,
    WipeMemoryAndAggro = 7,
    CrossFloorTracking = 8
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PersistentSurfaceKind : byte
{
    None = 0,
    EternalBlackFlame = 1,
    ThermalFlame = 2,
    GlacialIceSheet = 3,
    ConductiveWater = 4,
    ShiftingSand = 5,
    NavigableShadowPool = 6,
    ReconstructedStoneSpikes = 7
}

// --- Sub-especificações declarativas das 16 Peças ---

public sealed record TriggerGateSpec(
    SkillTriggerKind Trigger = SkillTriggerKind.OnManualCast,
    byte MaxRecursionDepth = 1,
    GazeConditionMode GazeMode = GazeConditionMode.None,
    IReadOnlyList<WatchedTargetActionKind>? WatchedTargetActions = null,
    EnvironmentStateRequirement EnvironmentRequirement = EnvironmentStateRequirement.Any,
    PartyRoleKind RequiredPartyRole = PartyRoleKind.Any,
    double VitalsThresholdRatio = 0.0,
    IReadOnlyList<string>? RequiredTargetTags = null);

public sealed record KinematicsAndGeometrySpec(
    int BounceCount = 0,
    int ChainCount = 0,
    int ChainRadiusSqm = 3,
    int ReachBonusSqm = 0,
    bool AllowDetachedOriginInRange = false,
    byte FootprintOverrideW = 0,
    byte FootprintOverrideH = 0,
    bool NonReflectableDirectForce = false);

public sealed record VitalityAndMeterSpec(
    VitalityPieceOpKind Mode = VitalityPieceOpKind.LayeredDamage,
    DamageLayerKind DamageLayer = DamageLayerKind.Elemental,
    DamageElement Element = DamageElement.Physical,
    double PotencyMultiplier = 1.0,
    string? CustomMeterId = null,
    int MeterDelta = 0,
    int MeterMin = 0,
    int MeterMax = 100,
    bool IsBipolarGauge = false,
    double OverloadThresholdRatio = 0.80,
    SacrificeResourceKind SacrificeKind = SacrificeResourceKind.None,
    double SacrificeAmount = 0.0,
    double SafeIntensityThresholdRatio = 0.45,
    double SelfBacklashMultiplier = 0.0,
    IReadOnlyList<double>? AllowedIntensityRatios = null,
    IReadOnlyList<string>? FixedWeaknessTags = null);

public sealed record MarkAndAccrualSpec(
    string MarkTag,
    MarkAnchorKind AnchorKind = MarkAnchorKind.Actor,
    MarkDetonationKind DetonationKind = MarkDetonationKind.OnConsumeCast,
    int DurationMs = 6000,
    int DelayOrIntervalMs = 1000,
    int StacksPerApplication = 1,
    int MaxStacksOrThreshold = 3,
    double CompoundInterestRate = 0.0,
    double WeakSpotCritMultiplier = 1.65,
    double AggroRadiusMultiplier = 1.0,
    double NightAggroBonusMultiplier = 1.0,
    double DetonationPotencyMultiplier = 2.0,
    DamageElement DetonationElement = DamageElement.Astral);

public sealed record ForceGravityTraversalSpec(
    ForceAndTraversalOpKind Mode = ForceAndTraversalOpKind.ImpulseVector,
    int DistanceSqm = 2,
    string? TargetMarkTag = null,
    GridDirection? GravityDownDirection = null,
    bool CrushToFloor = false,
    double StepCostMultiplier = 1.0,
    double WallSlamBonusMultiplier = 1.5,
    int WallSlamStunMs = 600,
    TraversalModeFlags TraversalFlags = TraversalModeFlags.None,
    int DurationMs = 4000,
    int EjectionImpulseSqm = 2);

public sealed record InterceptorNullifierAdaptSpec(
    InterceptorModeKind Mode = InterceptorModeKind.SpatialApproachBarrier,
    int PriorityTier = 60,
    int DurationMs = 4000,
    int InternalCooldownMs = 0,
    int ResourceOrMeterCostPerTrigger = 0,
    string? RequiredMeterId = null,
    double DamageReductionOrRedirectRatio = 1.0,
    bool SymmetricAffectsCaster = false,
    EquipmentSlotKind? DisarmedSlot = null,
    string? LinkedTargetTag = null,
    string? SealReleaseConditionTag = null,
    double AdaptationResistPerStack = 0.25,
    int AdaptationMaxStacks = 4,
    int DualMortalitySyncWindowMs = 3000,
    IReadOnlyList<string>? BypassDefenseTags = null,
    IReadOnlyList<string>? PerceptionCuttableDefenseTags = null);

public sealed record LoadoutFormOverrideSpec(
    string FormOrLoadoutId,
    OverrideTargetScope TargetScope = OverrideTargetScope.Self,
    byte StageIndex = 1,
    ushort? OutfitOverrideId = null,
    byte SizeFootprintOverride = 0,
    int DurationMs = 12000,
    int MinCastsBeforeUnlock = 0,
    bool SuspendBindingLimiter = false,
    double AttackMultiplier = 1.0,
    double DefenseMultiplier = 1.0,
    double SpeedMultiplier = 1.0,
    int UpkeepResourcePerSec = 0,
    IReadOnlyList<string>? ReplacementSkillIds = null);

public sealed record AutonomousEntitySpec(
    AutonomousEntityArchetype Archetype = AutonomousEntityArchetype.StandardSummon,
    string EntityTag = "guardian_construct",
    ushort SpriteOutfitId = 67,
    int BaseCount = 1,
    double StatScalingRatio = 0.65,
    int UpkeepResourcePerSec = 0,
    bool BodyBlock = true,
    int TetherRadiusSqm = 8,
    int DurationMs = 15000,
    bool ReturnReconAndManaOnDespawn = false,
    string? InheritanceTotalityTag = null,
    IReadOnlyList<SummonCommandKind>? AllowedCommands = null,
    IReadOnlyList<string>? GrantedEntitySkillIds = null);

public sealed record ChantVariantOptionSpec(
    string VariantId,
    int CastTimeMs,
    double ResourceCostMultiplier,
    double PotencyMultiplier,
    int BonusRangeSqm = 0,
    bool IgnoreFrontCoverLoS = false,
    int BonusDisplacementSqm = 0);

public sealed record SkillSlotMutationSpec(
    SkillSlotMutationMode Mode = SkillSlotMutationMode.CopyObservedOrSurvived,
    int VaultSlots = 1,
    int DurationMs = 15000,
    int TargetSuppressionMs = 10000,
    bool AllowGrantToAlly = false,
    double AllyPotencyBoostMultiplier = 1.0,
    int AllyRangeBonusSqm = 0,
    string? ComboPartnerSkillId = null,
    bool CooperativeTwoPlayersAllowed = false,
    int ComboWindowMs = 1800,
    string? ResultCombinedSkillId = null,
    IReadOnlyList<ChantVariantOptionSpec>? ChantVariants = null);

public sealed record WeightedRollOutcomeSpec(
    string OutcomeId,
    int Weight,
    string? GrantedLoadoutFormId = null,
    IReadOnlyList<string>? ReplacementSkillIds = null,
    double PotencyMultiplier = 1.0,
    bool IsJackpotOrEmergency = false);

public sealed record RollContractRuleDomainSpec(
    IReadOnlyList<WeightedRollOutcomeSpec>? WeightedOutcomes = null,
    RollModifierMode RollModifier = RollModifierMode.None,
    IReadOnlyList<string>? TargetConditionChecklist = null,
    StatAttribute? AttributeContestStat = null,
    bool ContestUsesMaxResource = false,
    bool AreaRuleAppliesToCaster = false,
    string? AreaRuleLawTag = null,
    DamageElement? DeclaredBonusAndVulnerableElement = null,
    int DurationMs = 10000);

public sealed record ControllerAndFormChainSpec(
    ActorControlOverrideMode Mode = ActorControlOverrideMode.SequentialFormChain,
    string? ChainId = null,
    byte MaxChainSteps = 6,
    int ChainWindowMs = 2500,
    double PotencyBonusPerChainStep = 0.18,
    double SpeedBonusPerChainStep = 0.10,
    bool AutoDodgeTelegraphs = false,
    int DurationMs = 4000);

public sealed record ProgressionEvolutionSpec(
    string TrackerId,
    int RequiredUsesOrFeats = 10,
    double BonusPerTier = 0.05,
    double HardBonusCap = 0.35,
    int PermanentMaxResourceReservation = 0,
    string? EvolvedSkillOrEntityId = null,
    bool DualIgnitionOverloadRisk = false);

public sealed record TemporalManipSpec(
    TemporalOperationMode Mode = TemporalOperationMode.TimeStopBubble,
    int DurationOrLookbackMs = 2500,
    int RadiusSqm = 5,
    bool FreezeProjectilesAndQueueImpulses = true,
    int TemporalResistanceAllowMs = 1000,
    bool RestoreBrokenConstructs = true);

public sealed record TopologicalPocketSpec(
    TopologicalLinkMode Mode = TopologicalLinkMode.BidirectionalPortalPair,
    int MaxDistanceSqm = 8,
    int DurationMs = 8000,
    bool RelayProjectilesPreservingVector = true,
    bool MirrorTargetSteps = false,
    bool BreakCapsuleOnHolderDamaged = true);

public sealed record PerceptualFilterSpec(
    PerceptualFilterMode Mode = PerceptualFilterMode.TrueStealth,
    int DurationMs = 6000,
    int RadiusSqm = 8,
    double SuppressPowerRatio = 0.90,
    int FutureSightLeadMs = 1500,
    bool ScalesWithAttackerHostileIntent = false,
    bool WipeMonsterThreatTable = false);

public sealed record ReactiveTerrainSpec(
    PersistentSurfaceKind Surface = PersistentSurfaceKind.None,
    int DurationMs = 8000,
    string? ZoneWeatherOverride = null,
    bool CarveOrReconstructWalls = false,
    int AutoRegenerateMapAfterMs = 10000);

/// <summary>
/// Envelope polimórfico limpo de uma peça combinável dentro de uma SpatialSkillDefinition.
/// </summary>
public sealed record ComposableSkillPiece(
    ComposablePieceKind Kind,
    TriggerGateSpec? TriggerGate = null,
    KinematicsAndGeometrySpec? Kinematics = null,
    VitalityAndMeterSpec? Vitality = null,
    MarkAndAccrualSpec? MarkAccrual = null,
    ForceGravityTraversalSpec? ForceTraversal = null,
    InterceptorNullifierAdaptSpec? Interceptor = null,
    LoadoutFormOverrideSpec? LoadoutOverride = null,
    AutonomousEntitySpec? AutonomousEntity = null,
    SkillSlotMutationSpec? SlotMutation = null,
    RollContractRuleDomainSpec? RollContractRule = null,
    ControllerAndFormChainSpec? ControllerChain = null,
    ProgressionEvolutionSpec? Progression = null,
    TemporalManipSpec? Temporal = null,
    TopologicalPocketSpec? Topological = null,
    PerceptualFilterSpec? Perceptual = null,
    ReactiveTerrainSpec? ReactiveTerrain = null);

// --- Regras Globais em Dados: Prioridades de Resolução, Políticas PvP/Boss/Raid, Limites de Segurança e Reações de Terreno ---

public sealed record ResolutionPriorityRuleDefinition(
    string RuleId,
    int PriorityTier,
    string WinnerTag,
    string LoserTag,
    string OutcomeBehavior);

public sealed record ResolutionPriorityTableDefinition(
    int CausalZeroTier = 100,
    int TimeStopTier = 90,
    int DomainAndAreaLawTier = 80,
    int SureHitAndConceptualPenetrationTier = 70,
    int BarrierAndIntangibilityTier = 65,
    int RedirectAndConditionalMortalityTier = 60,
    IReadOnlyList<ResolutionPriorityRuleDefinition>? ExplicitRules = null);

public sealed record SafetyLimitsDefinition(
    int MaxTriggerRecursionDepth = 3,
    bool EnforceFixedActiveEntityCapPerPlayer = false,
    double WorldTickBudgetCircuitBreakerMs = 38.0,
    int MaxProjectilesInFlightPerActor = 16,
    int MaxSkillRangeSqm = 18,
    int MaxActiveSurfaceCellsPerChunk = 96,
    int TemporalRingBufferHistoryTicks = 120);

public sealed record ContextPoliciesCatalogDefinition(
    int PvpTimeBubbleMaxMs = 1500,
    int PvpTimeRepeatImmunityMs = 12000,
    double BossTimeDilationMinClockScale = 0.35,
    int BossTimeDilationMaxMs = 1200,
    int PvpForcedControlOrTransformMaxMs = 2500,
    int PvpControlDiminishingImmunityMs = 10000,
    int PvpCaptureOrPocketMaxMs = 3500,
    double PvpCaptureBreakDamageHpRatio = 0.15,
    int PvpSensoryOrIllusionMaxMs = 3500,
    int PvpSkillStealBlockMaxMs = 10000,
    int PvpSkillStealRepeatImmunityMs = 20000,
    bool AllowPermanentSkillRemovalOnPlayers = false,
    double PvpExecutionMaxHpCapRatio = 0.35,
    double BossExecutionCapMultiplier = 4.50);

public sealed record TerrainElementalReactionRuleDefinition(
    string Id,
    PersistentSurfaceKind ExistingSurface,
    DamageElement IncomingElement,
    PersistentSurfaceKind ResultingSurface,
    double BonusBurstPotencyMultiplier,
    DamageElement BurstElement,
    int ResultingDurationMs);

/// <summary>
/// Diagnóstico explícito para mecânicas solicitadas e ainda inexistentes (nunca simplifica em silêncio).
/// </summary>
public sealed record MissingMechanicDiagnostic(
    string SkillId,
    string RequestedMechanicSlug,
    string Reason);

public static class MissingMechanicRegistry
{
    private static readonly HashSet<string> SupportedCanonicalSlugs = new(StringComparer.Ordinal)
    {
        // Onda 1..4 catálogo completo das 16 peças/subsistemas canônicos
        "time_stop", "state_rewind", "skipped_time", "undo_action", "delayed_effect", "accrual_interest",
        "mark_teleport", "position_swap", "portals", "pocket_dimension", "elastic_tether", "directional_gravity", "solid_permeation", "telekinesis",
        "spatial_barrier", "auto_defense", "elemental_intangibility", "defense_penetration", "power_nullify", "reflect_redirect", "progressive_adaptation", "energy_armor",
        "prevent_death", "conditional_mortality", "costly_regeneration", "banked_heal", "vital_sacrifice", "shared_vitality", "body_geometry", "persistent_curse_mark",
        "ritual_summon", "extracted_army", "resource_clones", "tethered_spirit", "autonomous_objects", "matter_life_creation", "summon_commands",
        "skill_copy", "skill_steal_grant", "devour_analyze", "identity_disguise", "target_analysis", "suppress_power", "weak_spot",
        "staged_transformation", "percentage_intensity", "loss_of_control", "conditional_evolution", "entity_fusion", "bipolar_gauge",
        "server_weighted_roll", "temporary_skill_set", "roll_modifier", "voluntary_restriction", "target_condition", "symmetric_area_law", "attribute_contest", "entity_contract",
        "perceptual_illusion", "body_puppeteer", "autonomous_combat_mode", "intent_sound_detection", "true_stealth",
        "persistent_reactive_terrain", "weather_day_night", "spatial_domain", "perception_sever", "form_chain", "chant_alteration", "living_weapon_ammo", "energy_redistribution", "ally_spell_amplify", "party_role_synergy",
        "sealing", "target_transform", "capture_release", "age_level_shift", "size_alteration", "sensory_deprivation",
        "invert_controls", "parry_riposte", "disarm_slot", "mark_execution", "gaze_trigger", "target_action_trigger",
        "future_prediction", "cross_floor_tracking", "memory_aggro_wipe",
        "destroy_reconstruct_terrain", "animate_objects", "extract_essence", "autonomous_pursuer", "advanced_traversal",
        "custom_resource_meter", "capped_usage_growth", "release_limiter", "fixed_weakness", "collective_charge", "combined_technique", "body_bar_swap"
    };

    public static bool IsSupported(string mechanicSlug) =>
        !string.IsNullOrWhiteSpace(mechanicSlug) && SupportedCanonicalSlugs.Contains(mechanicSlug.Trim());
}

/// <summary>
/// Gerador de impressão digital visual determinística para rejeitar qualquer par de skills com combinação visual idêntica.
/// </summary>
public static class VisualSignatureFingerprinter
{
    public static string ComputeCanonicalFingerprint(SkillVisualSpec v)
    {
        var proj = v.ProjectileArchetype ?? v.Archetype;
        var imp = v.ImpactArchetype ?? v.Archetype;
        var area = v.AreaArchetype ?? v.Archetype;
        var outline = NormalizeHex(v.OutlineColorHex, "#14101C");
        var p1 = NormalizeHex(v.PrimaryColorHex, "#000000");
        var p2 = NormalizeHex(v.SecondaryColorHex, "#000000");
        var p3 = NormalizeHex(v.AccentColorHex, "#FFFFFF");
        var scaleRounded = Math.Round(v.Scale, 2).ToString("F2", CultureInfo.InvariantCulture);
        var frameDur = v.FrameDurationMs == 0 ? (ushort)70 : v.FrameDurationMs;

        var sb = new StringBuilder(256);
        sb.Append($"A:{(byte)v.Archetype}|P:{(byte)proj}|I:{(byte)imp}|R:{(byte)area}|");
        sb.Append($"C:{p1},{p2},{p3},{outline}|F:{v.FrameCount}@{frameDur}|S:{scaleRounded}|K:{v.CameraShakePx}@{v.CameraShakeDurationMs}|");

        if (v.Layers is { Count: > 0 })
        {
            foreach (var l in v.Layers)
            {
                var lc = NormalizeHex(l.ColorHex, "#FFFFFF");
                var ls = Math.Round(l.ScaleMultiplier, 2).ToString("F2", CultureInfo.InvariantCulture);
                sb.Append($"L:{(byte)l.Archetype}:{lc}:{l.DelayMs}:{l.DurationMs}:{ls}:{l.Alpha}|");
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private static string NormalizeHex(string? hex, string fallback) =>
        string.IsNullOrWhiteSpace(hex) ? fallback : hex.Trim().ToUpperInvariant();
}
