using System.Text.Json.Serialization;
using Slopia.Contracts;

namespace Slopia.Content;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PhenomenonKind : byte
{
    Gravity = 0,
    Mirror = 1,
    Blood = 2,
    Chrono = 3,
    Shadow = 4,
    Flame = 5,
    Sonic = 6,
    Sever = 7,
    Void = 8,
    Crystal = 9,
    Volt = 10,
    Venom = 11
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum InnateFragmentSlot : byte
{
    CoreEssence = 0,
    TriggerRule = 1,
    PayoffMutation = 2
}

/// <summary>
/// Fragmento modular aprovado em dados para composição de Individualidades Únicas.
/// A combinação de 2 Fontes de Poder × Essência × Gatilho/Condição × Mutação de Payoff × Votos × Rotas da Constelação
/// torna dois personagens idênticos estatisticamente quase impossíveis sem usar IA em runtime no servidor.
/// </summary>
public sealed record InnateFragmentDefinition(
    string Id,
    InnateFragmentSlot Slot,
    string NameKey,
    string SummaryKey,
    PowerGrade Grade,
    double RarityWeight,
    PhenomenonKind Phenomenon,
    ActivationConditionKind ConditionKind,
    double ConditionThreshold,
    int BaseMaxStacks,
    IReadOnlyList<RealtimeEffectOperation> PayoffEffects,
    SkillVisualSpec AuraVisual);

/// <summary>
/// Nó declarativo da Constelação Radial Unificada (Anéis 0..6, Rotas de Fonte e Pontes de Sinergia).
/// </summary>
public sealed record ConstellationNodeDefinition(
    string NodeId,
    string NameKey,
    string DescriptionKey,
    byte Ring,
    string? PowerSourceId,
    bool IsBridgeNode,
    IReadOnlyList<string> ParentNodeIds,
    int RequiredLevel,
    byte PointCost,
    byte RequiredAwakeningStage,
    string? GrantedSkillId,
    int BonusMaxHp,
    int BonusMaxResource,
    int BonusAttackPower);

/// <summary>
/// Regra declarativa de Ressonância Cooperativa em tempo real no mapa (substitui matriz C# hardcoded).
/// </summary>
public sealed record PhenomenonResonanceRuleDefinition(
    string Id,
    string NameKey,
    string DescriptionKey,
    PhenomenonKind FirstPhenomenon,
    PhenomenonKind SecondPhenomenon,
    double BonusDamageMultiplier,
    int AllyShieldAmount,
    int RadiusSqm,
    DamageElement Element,
    SkillVisualSpec Visual);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EnergyBehaviorKind : byte
{
    SteadyRegen = 0,
    MomentumOnHit = 1,
    ComboCadence = 2,
    SacrificeAndDrain = 3,
    BurstReserve = 4,
    NullificationCounter = 5,
    TacticalFocus = 6
}

/// <summary>
/// Vocação base (uma das 26 classes): define atributos base, armas compatíveis e comportamento da energia.
/// 100% declarativa em data/vocations/vocations.json.
/// </summary>
public sealed record VocationDefinition(
    string Id,
    string NameKey,
    string ArchetypeKey,
    string SummaryKey,
    string ResourceNameKey,
    string DefaultPowerSourceId,
    StatAttribute PrimaryStat,
    StatAttribute SecondaryStat,
    int BaseMaxHp,
    int BaseMaxEnergy,
    int BaseAttackPower,
    int BaseDefense,
    int HpPerLevel,
    int EnergyPerLevel,
    int EnergyRegenPerSecond,
    EnergyBehaviorKind EnergyBehavior,
    int EnergyGainOnHit,
    IReadOnlyList<string> PreferredWeaponCategories,
    IReadOnlyList<DamageElement> PreferredElements);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SkillTreeNodeKind : byte
{
    Active = 0,
    Modifier = 1,
    Passive = 2,
    Keystone = 3,
    Supreme = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TreeEvolutionStage : byte
{
    Early = 0,
    Mid = 1,
    Late = 2
}

/// <summary>
/// Nó pertencente a uma variante de árvore de 75 nós de uma Individualidade.
/// Composição padrão por variante: 15 ativas, 12 modificadores, 40 passivas, 6 keystones e 2 supremas.
/// </summary>
public sealed record VariantTreeNodeDefinition(
    string NodeId,
    string NameKey,
    string DescriptionKey,
    SkillTreeNodeKind Kind,
    TreeEvolutionStage Stage,
    byte Tier,
    IReadOnlyList<string> ParentNodeIds,
    int RequiredLevel,
    byte PointCost,
    string? GrantedSkillId,
    string? TargetModifierTag,
    int BonusMaxHp,
    int BonusMaxResource,
    int BonusAttackPower,
    int BonusDefense,
    double DamageMultiplierBonus,
    int CooldownReductionMs,
    IReadOnlyList<string> ProducedMarkers,
    IReadOnlyList<string> ConsumedMarkers);

/// <summary>
/// Nó de ponte (6 a 10 por variante, além dos 75 nós base), baseado em marcadores semânticos
/// (nunca pares fixos), exibido apenas quando o personagem puder utilizar os dois lados.
/// </summary>
public sealed record BridgeNodeDefinition(
    string BridgeId,
    string NameKey,
    string DescriptionKey,
    string AnchorNodeId,
    byte PointCost,
    int RequiredLevel,
    IReadOnlyList<string> RequiredLeftMarkers,
    IReadOnlyList<string> RequiredRightMarkers,
    IReadOnlyList<string> EmittedMarkers,
    double ComboBonusMultiplier,
    int InternalCooldownMs,
    int MaxChainDepth,
    string? TriggeredSkillId = null,
    bool AllowSameIndividuality = true);

/// <summary>
/// Variante de árvore de uma Individualidade (até 3 por Individualidade), com estilo e linha de evolução próprios.
/// </summary>
public sealed record TreeVariantDefinition(
    string VariantId,
    string IndividualityId,
    string NameKey,
    string PlaystyleSummaryKey,
    string EvolutionArcKey,
    string PlaystyleArchetype,
    bool IsApproved,
    IReadOnlyList<string> SignatureMarkers,
    IReadOnlyList<VariantTreeNodeDefinition> Nodes,
    IReadOnlyList<BridgeNodeDefinition> Bridges,
    bool IsPureSkillsOnlyTree = false);

/// <summary>
/// Regra declarativa de raridade de sorteio por Grau de Individualidade (escala estilo JJK:
/// quanto mais forte o Grau, menor o peso; Anomaly / Acima do Especial possui chance fixa de 0,1% por personagem).
/// </summary>
public sealed record IndividualityGradeRarityRule(
    PowerGrade Grade,
    double DefaultRollWeight,
    double? FixedChancePerCharacter = null,
    string ColorHex = "#CBD5E1");

/// <summary>
/// Individualidade: conjunto de poderes com identidade própria e até 3 variantes de árvore distintas.
/// Referência original da obra existe apenas no software privado de aprovação, nunca nos dados públicos.
/// </summary>
public sealed record IndividualityDefinition(
    string Id,
    string NameKey,
    string FantasySummaryKey,
    string PowerSourceId,
    PowerGrade Grade,
    double RollWeight,
    int PriorityTier,
    IReadOnlyList<string> VariantIds,
    bool IsPhysicalOnly = false,
    double? FixedRollChance = null);

/// <summary>
/// Regras globais da Árvore Completa de 6 Caminhos, orçamento de pontos e custo de redistribuição (em dados).
/// </summary>
public sealed record CharacterTreeRulesDefinition(
    int MinIndividualities = 2,
    int MaxIndividualities = 6,
    int TotalPaths = 6,
    int MinPathsPerIndividuality = 1,
    int MaxPathsPerIndividuality = 3,
    int MaxLevelSkillPoints = 100,
    int BaseRespecGoldCost = 250,
    int RespecGoldCostPerPreviousRespec = 150,
    int RespecGoldCostPerAllocatedNode = 10,
    int ExpectedNodesPerVariant = 75,
    int ExpectedActivesPerVariant = 15,
    int ExpectedModifiersPerVariant = 12,
    int ExpectedPassivesPerVariant = 40,
    int ExpectedKeystonesPerVariant = 6,
    int ExpectedSupremesPerVariant = 2,
    int MinBridgesPerVariant = 6,
    int MaxBridgesPerVariant = 10,
    int MaxBridgeChainDepth = 3,
    int MaxLevelAttributePoints = 100,
    int AttributeEarlyPointsCapLevel = 100,
    int AttributePointsPerLevelUpToCap = 2,
    int AttributePointsPerLevelAfterCap = 1);

/// <summary>
/// Regras data-driven de escalonamento dos 18 atributos puros 1-para-1 (curvas estilo LoL valor bruto -> % assintótica
/// + curvas sublineares contínuas para nível infinito sem overflow nem explosão de poder).
/// </summary>
public sealed record AttributeScalingRulesDefinition(
    double SublinearKnee = 60.0,
    double SublinearExponent = 0.65,
    double AttackBasePerPoint = 2.5,
    double MaxHpBasePerPoint = 18.0,
    double SkillPowerBasePerPoint = 0.01,
    double EnergyRegenBasePerPoint = 1.0,
    double MaxEnergyBasePerPoint = 12.0,
    double VitalRegenBasePerPoint = 1.5,
    double CritDamageBasePerPoint = 0.015,
    double SummonPowerBasePerPoint = 0.012,
    double ArmorRawPerPoint = 3.0,
    double ArmorHalfPointK = 100.0,
    double MagicResistRawPerPoint = 3.0,
    double MagicResistHalfPointK = 100.0,
    double CooldownHasteRawPerPoint = 4.0,
    double CooldownHasteMaxRatio = 0.75,
    double CooldownHasteHalfPointK = 120.0,
    double AttackSpeedRawPerPoint = 5.0,
    double AttackSpeedMaxBonus = 3.0,
    double AttackSpeedHalfPointK = 350.0,
    double MoveSpeedRawPerPoint = 4.0,
    double MoveSpeedMaxBonus = 1.80,
    double MoveSpeedHalfPointK = 320.0,
    double CritChanceRawPerPoint = 4.0,
    double CritChanceMaxBonus = 0.80,
    double CritChanceHalfPointK = 300.0,
    double LifestealRawPerPoint = 3.0,
    double LifestealMaxRatio = 0.35,
    double LifestealHalfPointK = 260.0,
    double TenacityRawPerPoint = 4.0,
    double TenacityMaxRatio = 0.65,
    double TenacityHalfPointK = 260.0,
    double DefensePenetrationRawPerPoint = 4.0,
    double DefensePenetrationMaxRatio = 0.65,
    double DefensePenetrationHalfPointK = 320.0,
    double EvasionRawPerPoint = 3.0,
    double EvasionMaxChance = 0.45,
    double EvasionHalfPointK = 340.0,
    double StatusDurationRawPerPoint = 4.0,
    double StatusDurationMaxBonus = 1.50,
    double StatusDurationHalfPointK = 300.0,
    double StatusPotencyRawPerPoint = 4.0,
    double StatusPotencyMaxBonus = 1.50,
    double StatusPotencyHalfPointK = 300.0,
    double SummonDurationRawPerPoint = 4.0,
    double SummonDurationMaxBonus = 2.00,
    double SummonDurationHalfPointK = 300.0,
    double AreaSizeRawPerPoint = 4.0,
    double AreaSizeMaxBonus = 1.00,
    double AreaSizeHalfPointK = 350.0,
    double SkillResetRawPerPoint = 3.0,
    double SkillResetMaxChance = 0.35,
    double SkillResetHalfPointK = 360.0,
    double LuckRawPerPoint = 3.0,
    double LuckMaxBonus = 0.50,
    double LuckHalfPointK = 320.0);
