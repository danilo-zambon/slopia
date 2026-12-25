using Slopia.Contracts;

namespace Slopia.Content;

/// <summary>
/// Regras declarativas do sistema unificado de Energia (Reserva, Saída e Controle),
/// Aprimoramento Corporal e Exaustão — todas as durações em segundos.
/// </summary>
public sealed record EnergySystemRulesDefinition(
    string EnergyNameKey = "term.energy.name",
    string BodyReinforcementNameKey = "term.body_reinforcement.name",
    string ExhaustionNameKey = "term.energy_exhaustion.name",
    int BaseReserve = 100,
    int BaseOutput = 20,
    int BaseControl = 20,
    int BodyReinforcementDrainPerSecond = 8,
    double BodyReinforcementAttackBonus = 0.22,
    double BodyReinforcementDefenseBonus = 0.25,
    double BodyReinforcementSpeedBonus = 0.12,
    double ExhaustionThresholdRatio = 0.05,
    double ExhaustionDurationSeconds = 6.0,
    double ExhaustionOutputPenaltyRatio = 0.35,
    double ExhaustionSpeedPenaltyRatio = 0.20,
    double ZoneOutputBonusRatio = 0.20,
    double ZoneControlBonusRatio = 0.25,
    double ZoneEnergyRegenBonusRatio = 0.35);

/// <summary>
/// Regras declarativas de Cura Reversa: custo alto, Controle mínimo, recarga em segundos,
/// afinidade em Clérigo, Paladino e Xamã (equivalente naturalista), e proibição absoluta de reviver.
/// </summary>
public sealed record ReverseHealRulesDefinition(
    string NameKey = "term.reverse_heal.name",
    int EnergyCost = 48,
    int MinimumControlRequired = 30,
    double CooldownSeconds = 10.0,
    int BaseHealAmount = 85,
    double ControlScalingPerPoint = 2.4,
    bool AllowRevive = false,
    IReadOnlyList<string>? AffinityVocationIds = null,
    double AffinityCostDiscountRatio = 0.20,
    int AffinityMinControlDiscount = 8);

/// <summary>
/// Regras declarativas do Golpe Crítico Especial ("Faísca Negra", termo provisório em i18n):
/// chance base de 1% a 3% com teto, crescendo em sequência e concedendo o estado Zona (em segundos).
/// </summary>
public sealed record SpecialCritRulesDefinition(
    string NameKey = "term.special_crit.name",
    string ZoneStateNameKey = "term.zone_state.name",
    double BaseChanceMin = 0.01,
    double BaseChanceMax = 0.03,
    double MaxChanceCap = 0.25,
    double ConsecutiveChainBonus = 0.04,
    double ChainWindowSeconds = 8.0,
    double DamageMultiplier = 2.25,
    double ZoneDurationSeconds = 12.0,
    int EnergyRestoreOnTrigger = 20);

public sealed record EnergyCombatSystemsDefinition(
    EnergySystemRulesDefinition Energy,
    ReverseHealRulesDefinition ReverseHeal,
    SpecialCritRulesDefinition SpecialCrit)
{
    public static EnergyCombatSystemsDefinition CreateDefault() => new(
        new EnergySystemRulesDefinition(),
        new ReverseHealRulesDefinition(AffinityVocationIds: ["clerigo", "paladino", "xama"]),
        new SpecialCritRulesDefinition());
}

/// <summary>
/// Regras declarativas de Expansão de Domínio (Evolução III, duração em segundos, acerto garantido,
/// queima temporária da individualidade, contramedidas e confronto de domínios).
/// </summary>
public sealed record DomainRulesDefinition(
    string NameKey = "term.domain_expansion.name",
    string BurnoutNameKey = "term.individuality_burnout.name",
    byte RequiredEvolutionStage = 3,
    double DefaultDurationSeconds = 10.0,
    double MinDurationSeconds = 5.0,
    double MaxDurationSeconds = 18.0,
    double IndividualityBurnoutSeconds = 12.0,
    double SimpleDomainDurationSeconds = 5.0,
    int SimpleDomainEnergyCost = 35,
    double SimpleDomainCooldownSeconds = 16.0,
    double HollowBasketDurationSeconds = 6.0,
    int HollowBasketEnergyCost = 30,
    double HollowBasketCooldownSeconds = 18.0,
    double FallingBlossomDurationSeconds = 4.0,
    int FallingBlossomEnergyCost = 25,
    double FallingBlossomCooldownSeconds = 14.0,
    double FallingBlossomSureHitMitigation = 0.65,
    double ClashResolutionSeconds = 2.5);

/// <summary>
/// Voto Vinculante declarativo (Ação, Condição, Tempo, Informação ou Custo) com orçamento e penalidade por quebra.
/// </summary>
public sealed record BindingVowDefinition(
    string Id,
    string NameKey,
    string DescriptionKey,
    BindingVowCategory Category,
    int BudgetCost,
    double DurationSeconds,
    double OutputBonusRatio,
    double ReserveBonusRatio,
    double DamageBonusRatio,
    double BreakPenaltySeconds,
    double BreakDamagePenaltyRatio,
    double BreakEnergyDrainRatio);

public sealed record BindingVowCatalogDefinition(
    int MaxVowSlots = 3,
    int MaxVowBudget = 10,
    double DefaultBreakPenaltySeconds = 20.0,
    IReadOnlyList<BindingVowDefinition>? Vows = null);

public sealed record DomainAndVowsCatalogDefinition(
    DomainRulesDefinition Domain,
    BindingVowCatalogDefinition Vows)
{
    public static DomainAndVowsCatalogDefinition CreateDefault() => new(
        new DomainRulesDefinition(),
        new BindingVowCatalogDefinition());
}

// --- Fase 3: Origens (80/14/4/2), Clãs (8-12), Graus/Promoção, Missões por Zona & Véus ---

public sealed record CharacterOriginDefinition(
    CharacterOriginKind Origin,
    string NameKey,
    string DescriptionKey,
    double ProbabilityWeight,
    double EnergyReserveMultiplier,
    bool PhysicalOnlyIndividualities,
    double PhysicalStatBonusMultiplier,
    bool GrantsClanMembership,
    bool GrantsVesselBonus);

public sealed record ClanDefinition(
    string Id,
    string NameKey,
    string TraitDescriptionKey,
    string CommonTechniqueSkillId,
    IReadOnlyList<string> RivalClanIds,
    IReadOnlyList<string> ClanMissionIds,
    StatAttribute BonusStat,
    int BonusAmount);

public sealed record OriginsAndClansCatalogDefinition(
    IReadOnlyList<CharacterOriginDefinition> Origins,
    IReadOnlyList<ClanDefinition> Clans)
{
    public static OriginsAndClansCatalogDefinition CreateDefault() => new([], []);
}

public sealed record GradePromotionRequirementDefinition(
    PowerGrade TargetGrade,
    int RequiredLevel,
    int RequiredMissionsCompleted,
    string ExamVeilId,
    string ExamBossTemplateId,
    double ExamTimeLimitSeconds);

public sealed record ZoneMissionDefinition(
    string Id,
    string ZoneId,
    string TitleKey,
    string DescriptionKey,
    PowerGrade MinimumGrade,
    string TargetMonsterTemplateId,
    int RequiredKills,
    int RewardGold,
    int RewardXp,
    int PromotionPoints,
    string? ClanId = null);

public sealed record GradesAndMissionsCatalogDefinition(
    IReadOnlyList<GradePromotionRequirementDefinition> Promotions,
    IReadOnlyList<ZoneMissionDefinition> ZoneMissions)
{
    public static GradesAndMissionsCatalogDefinition CreateDefault() => new([], []);
}

// --- Fase 4: Maldições (Exorcismo/Absorção + Fragmentos de Boss), Bosses Adaptativos & Bestiário ---

public sealed record CurseRulesDefinition(
    int MaxAbsorbedCursesBase = 6,
    int MaxAbsorbedCursesPerGradeStep = 2,
    bool PermanentLossOnAbsorbedCurseDeath = true,
    int BossFragmentsForSpecialRelicCraft = 5,
    int ExorcismBonusXp = 120,
    int ExorcismBonusGold = 65);

public sealed record AdaptiveBossRulesDefinition(
    double ResistanceStepPerRepeat = 0.12,
    double MaxAdaptiveResistanceCap = 0.65,
    double AdaptationDecayWindowSeconds = 20.0);

public sealed record BestiaryEntryDefinition(
    string MonsterTemplateId,
    string LoreKey,
    IReadOnlyList<DamageElement> Weaknesses,
    PowerGrade CurseGrade,
    bool IsCurseEntity,
    int KillsForStudyTier1,
    int KillsForStudyTier2,
    double Tier1BonusDamageRatio,
    double Tier2BonusDamageRatio,
    int BossFragmentDropCount = 0);

public sealed record CursesAndBestiaryCatalogDefinition(
    CurseRulesDefinition CurseRules,
    AdaptiveBossRulesDefinition AdaptiveBossRules,
    IReadOnlyList<BestiaryEntryDefinition> Bestiary)
{
    public static CursesAndBestiaryCatalogDefinition CreateDefault() => new(
        new CurseRulesDefinition(),
        new AdaptiveBossRulesDefinition(),
        []);
}
