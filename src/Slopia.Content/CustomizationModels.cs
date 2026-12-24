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
