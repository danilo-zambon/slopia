using System.Text.Json.Serialization;
using Slopia.Contracts;

namespace Slopia.Content;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChoreographyStepKind : byte
{
    None = 0,
    ConvergeOrbs = 1,
    MovingWaveProjectile = 2,
    ContinuousGravityVortex = 3,
    DirectionalSlashFan = 4,
    RapidMultiHitWeb = 5,
    DelayedBodyExplosion = 6,
    SkyDropStrike = 7,
    WallSlamKnockback = 8,
    BlackFlashImpact = 9,
    DomainSynergyDetonation = 10,
    DecoyStealthSwap = 11,
    ToggleAsymptoticBarrier = 12,
    ToggleGodspeedWhirlwind = 13,
    ElasticTetherAttachOrYank = 14,
    RapidCardVolley = 15,
    SacrificeVowTransformation = 16,
    DebrisLeapSmash = 17,
    ExpandAnimeDomain = 18,
    LightningDashPalm = 19,
    AbsorbCurseOrb = 20,
    ConsumeStockpileSpiralBeam = 21,
    AdaptiveGuardianSummon = 22,
    SonicCommandFreeze = 23,
    ReflectiveWordBarrier = 24,
    DrainAllEnergySolarBeam = 25,
    SummonCapturedSpirit = 26,
    DeployOrRecallCapturedArmy = 27,
    MimicCopyOrCastSkill = 28,
    ChainJailZetsuBind = 29,
    JudgmentChainSentence = 30,
    TenShadowsSummonSingle = 31,
    TenShadowsSummonChimera = 32,
    TenShadowsBorrowAbility = 33,
    StationaryBladeStormZone = 34,
    RapidPalmBarrageWithKnockback = 35,
    PoraoRerollRelicD6 = 36,
    ArchonInfiniteSourceToggle = 37,
    ArchonSubmissionDecreeToggle = 38,
    ArchonSixPathsHeritageToggle = 39,
    ArchonGatesOfCreation = 40,
    ArchonPrimordialMycelium = 41,
    ArchonDomainAbsolutePantheon = 42,
    ArchonHeavensJudgment = 43,
    ArchonLegionOfReflections = 44,
    ArchonInviolableExistenceToggle = 45,
    ArchonCelestialDragonDiveToggle = 46,
    ArchonRouletteOfDestiny = 47,
    ArchonVeilOfNonexistenceToggle = 48,
    ArchonSovereignWill = 49,
    ArchonAbsoluteSentence = 50,
    ArchonEventHorizon = 51,
    ArchonEternalFlameToggle = 52,
    ArchonAllPantheonsBlessing = 53,
    ArchonTimeZero = 54,
    ArchonTimeReversal = 55,
    ArchonFinalJudgmentBigBang = 56
}

public sealed record ChoreographyStepSpec(
    ChoreographyStepKind Kind,
    int DelayMs = 0,
    int DurationMs = 600,
    int IntervalMs = 200,
    int RadiusSqm = 1,
    int DistanceSqm = 6,
    int HitCount = 1,
    double PotencyMultiplier = 1.0,
    DamageElement Element = DamageElement.Physical,
    StatAttribute ScalingStat = StatAttribute.Focus,
    int KnockbackSqm = 0,
    int WallSlamStunMs = 0,
    double WallSlamBonusMultiplier = 1.0,
    int StunDurationMs = 0,
    bool DestroysTemporaryWalls = false,
    string? VfxAssetId = null,
    string? SecondaryVfxAssetId = null,
    VfxAnchorMode AnchorMode = VfxAnchorMode.CenterpieceWorld,
    VfxBlendMode BlendMode = VfxBlendMode.Additive,
    float WorldScaleTiles = 2.0f,
    ushort HitstopMs = 0,
    ScreenFlashMode FlashMode = ScreenFlashMode.None,
    ushort FlashDurationMs = 0,
    byte CameraShakePx = 0,
    ushort CameraShakeDurationMs = 0,
    string? SynergyDomainThemeId = null,
    bool BypassesShields = false,
    double HealSelfPotency = 0.0,
    bool CleanseDebuffs = false,
    int SummonCount = 1,
    bool AdaptiveGuardian = false,
    string? SummonName = null,
    ushort SummonOutfitId = 67);

public sealed record AnimeDomainBehaviorSpec(
    string DomainThemeId,
    string? CenterpieceAssetId,
    string? BackdropAssetId,
    string PrimaryColorHex,
    int RadiusSqm,
    int DurationMs,
    int TickIntervalMs,
    bool ParalyzesNonImmuneEnemies = false,
    bool RainOfSlashesPerTick = false,
    string? TickSlashVfxAssetId = null,
    double TickPotencyMultiplier = 0.65,
    DamageElement TickElement = DamageElement.Physical);

public sealed record AnimeTetherBehaviorSpec(
    string ColorHex,
    string StyleKind,
    int DurationMs,
    int MaxRangeSqm,
    double YankPotencyMultiplier,
    int YankWallSlamStunMs,
    string? AttachVfxAssetId = null);

public sealed record AnimePersistentAuraSpec(
    string AuraAssetId,
    int DurationMs,
    bool GrantsAfterimageTrail = false,
    bool GrantsInfinityBarrier = false,
    bool GrantsWhirlwindCounter = false,
    bool GrantsZoneState = false,
    double SpeedMultiplier = 1.0,
    double OutputDamageMultiplier = 1.0,
    int EnergyDrainPerSecond = 0,
    int PostExpiryExhaustMs = 0,
    string? CounterVfxAssetId = null);

/// <summary>
/// Especificação declarativa para skills "ativas passivas" (ligar/desligar) com suporte aos 4 modelos de custo:
/// 1) Dreno de Mana/Energia por segundo (fixo ou crescente até um teto);
/// 2) Dreno de Vida por segundo (fixo ou crescente até um teto);
/// 3) Sacrifício/Reserva de Vida Máxima enquanto ativa (restaurada ao desligar);
/// 4) Sacrifício/Reserva de Mana/Energia Máxima enquanto ativa (restaurada ao desligar).
/// </summary>
public sealed record AnimeSustainedToggleSpec(
    double ResourceDrainPerSecond = 0.0,
    double ResourceDrainRampPerSecond = 0.0,
    double MaxResourceDrainPerSecond = 0.0,
    int TriggerExtraResourceCost = 0,
    double HpDrainPerSecond = 0.0,
    double HpDrainRampPerSecond = 0.0,
    double MaxHpDrainPerSecond = 0.0,
    int MinHpFloor = 1,
    double ReservedMaxHpPercent = 0.0,
    int ReservedMaxHpFlat = 0,
    double ReservedMaxResourcePercent = 0.0,
    int ReservedMaxResourceFlat = 0,
    int ToggleOffCooldownMs = 1500,
    int PostDeactivateExhaustMs = 0,
    int PeriodicDrainAuraRadiusSqm = 0,
    double PeriodicDrainAuraPotency = 0.0,
    double PeriodicDrainAuraLifestealRatio = 0.0,
    int PeriodicDrainAuraManaSteal = 0,
    double EmpowerSkillTagBonus = 0.0,
    string? EmpowerSkillIdPrefix = null,
    bool RendersGroundBackdrop = false,
    float AuraWorldScaleTiles = 2.6f,
    bool SummonsGuardianWhileActive = false,
    ushort GuardianOutfitId = 9012,
    string? GuardianName = null,
    bool GrantsAdaptationWheel = false);

/// <summary>
/// Coreografia multi-fase 100% orientada a dados que governa como a skill se comporta
/// tick-a-tick no servidor 20 Hz e como seus efeitos 2D HD são orquestrados no cliente.
/// </summary>
public sealed record SkillChoreographySpec(
    bool CanMoveWhileChanneling = false,
    bool InterruptibleByHardCc = true,
    string? ChannelVfxAssetId = null,
    string? ChannelSpeechKey = null,
    IReadOnlyList<ChoreographyStepSpec>? Steps = null,
    AnimeDomainBehaviorSpec? DomainBehavior = null,
    AnimeTetherBehaviorSpec? TetherBehavior = null,
    AnimePersistentAuraSpec? PersistentAura = null,
    AnimeSustainedToggleSpec? SustainedToggle = null);

public sealed record VfxManifestAssetEntry(
    string AssetId,
    string RelativePath,
    int FrameWidth,
    int FrameHeight,
    int FrameCount,
    int Fps,
    string BlendMode,
    string KeyMode,
    string Source);

public sealed record VfxManifestDocument(
    int Version,
    string GeneratedAt,
    int NanoBananaCount,
    int HdSynthCount,
    IReadOnlyList<VfxManifestAssetEntry> Assets);
