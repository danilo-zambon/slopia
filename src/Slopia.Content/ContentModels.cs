using System.Text.Json.Serialization;
using Slopia.Contracts;

namespace Slopia.Content;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StatAttribute : byte
{
    Might = 0,
    Fortitude = 1,
    Focus = 2,
    Willpower = 3,
    Agility = 4,
    Precision = 5,
    Defense = 6,
    MaxEnergy = 7,
    CooldownHaste = 8,
    AttackSpeed = 9,
    VitalRegen = 10,
    CritDamage = 11,
    MagicResist = 12,
    Lifesteal = 13,
    Tenacity = 14,
    DefensePenetration = 15,
    SummonPower = 16,
    Evasion = 17,
    StatusDuration = 18,
    StatusPotency = 19,
    SummonDuration = 20,
    AreaSize = 21,
    SkillResetChance = 22,
    Luck = 23
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DamageElement : byte
{
    Physical = 0,
    Thermal = 1,
    Cryo = 2,
    Voltaic = 3,
    Astral = 4,
    Radiant = 5,
    Umbral = 6,
    Corrosive = 7
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RealtimeEffectOpKind : byte
{
    DirectDamage = 0,
    PeriodicDamage = 1,
    DirectHeal = 2,
    ShieldBarrier = 3,
    ResourceDelta = 4,
    MovementControl = 5,
    Displacement = 6,
    ParryWindow = 7,
    ApplyMark = 8,
    ConsumeMark = 9,
    SpawnTemporaryWall = 10,
    SpawnGroundTrap = 11,
    SummonEntity = 12,
    ExpandSpatialDomain = 13,
    SpeedModifier = 14
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ActivationConditionKind : byte
{
    None = 0,
    SelfHpBelowPercent = 1,
    TargetHpBelowPercent = 2,
    RequiresActiveMark = 3,
    RequiresResourceAbovePercent = 4,
    RequiresStationaryCharge = 5,
    RequiresActiveBindingVow = 6,
    RequiresParrySuccess = 7,
    InsideOwnDomain = 8
}

/// <summary>
/// Fonte/Escola de Poder do universo (Decisão 1.A — todo personagem combina 2 Fontes + 1 Individualidade Única).
/// 100% declarativa em dados versionados.
/// </summary>
public sealed record PowerSourceDefinition(
    string Id,
    string NameKey,
    string SummaryKey,
    string ResourceNameKey,
    int BaseMaxResource,
    int RegenPerSecond,
    StatAttribute PrimaryStat,
    StatAttribute SecondaryStat,
    IReadOnlyList<DamageElement> PreferredElements);

/// <summary>
/// Grupo de exaustão estilo Tibia (ex.: attack 2000ms, healing 1000ms, support 1000ms, domain 4000ms).
/// </summary>
public sealed record ExhaustGroupDefinition(
    string Id,
    string NameKey,
    int DefaultCooldownMs);

/// <summary>
/// Matriz declarativa 2D em sqm (ex.: ondas, feixes, cruzes e explosões rotacionáveis para N/E/S/W).
/// 'C' marca a origem (conjurador ou tile alvo), '1' marca tile atingido, '0' ou '.' ignora.
/// Orientação base da matriz no arquivo: Norte (para cima, Y decrescente).
/// </summary>
public sealed record TileMaskDefinition(
    string Id,
    IReadOnlyList<string> Rows);

/// <summary>
/// Faixa controlada de Índice de Poder por Grau (substitui o antigo nivelamento de -25% a +30%).
/// </summary>
public sealed record GradePowerBandDefinition(
    PowerGrade Grade,
    string NameKey,
    double MinPowerIndex,
    double MaxPowerIndex,
    double DropOrAwakenWeight,
    int MinRequiredConstraints,
    double MaxCrowdControlDutyCycle);

public sealed record ActivationConditionSpec(
    ActivationConditionKind Kind,
    double ThresholdValue = 0.0,
    string? RequiredTag = null);

public sealed record BindingVowConstraintSpec(
    string Id,
    string DescriptionKey,
    double SelfPenaltySeverity,
    bool ForbidsSelfHeal = false,
    bool ExposesPositionOrAura = false,
    double IncomingDamageMultiplier = 1.0);

public sealed record RealtimeEffectOperation(
    RealtimeEffectOpKind Op,
    StatAttribute ScalingStat = StatAttribute.Might,
    double PotencyMultiplier = 1.0,
    DamageElement Element = DamageElement.Physical,
    int DurationMs = 0,
    int TickIntervalMs = 0,
    int RadiusSqm = 0,
    int DisplacementSqm = 0,
    bool SureHitInsideDomain = false,
    string? StatusOrMarkTag = null);

/// <summary>
/// Regra declarativa de custo de movimento por terreno no grid (ex.: estrada mais rápida, areia mais lenta).
/// </summary>
public sealed record TerrainMovementRuleDefinition(
    TerrainTileKind Terrain,
    double StepCostMultiplier);

/// <summary>
/// Regras globais de ritmo e combate em tempo real definidas em dados (sem hardcode no servidor).
/// </summary>
public sealed record CombatRulesDefinition(
    int LegacyTurnBaseMs = 2000,
    int GlobalCooldownMs = 300,
    double AgilitySpeedBonusPerPoint = 0.015,
    double LevelSpeedBonusPerLevel = 0.008,
    double OffensiveAttackMultiplier = 1.20,
    double OffensiveDefenseMultiplier = 0.75,
    double BalancedAttackMultiplier = 1.00,
    double BalancedDefenseMultiplier = 1.00,
    double DefensiveAttackMultiplier = 0.75,
    double DefensiveDefenseMultiplier = 1.30,
    int BaseCapacityOz = 1200,
    int CapacityPerLevelOz = 50,
    int CapacityPerMightOz = 30,
    double PveDeathXpLossPercent = 0.08,
    double PvpDeathXpLossPercent = 0.10,
    double PveBackpackDropChance = 0.25,
    double PveEquipmentDropChance = 0.05,
    int ItemUseCooldownMs = 1000);

/// <summary>
/// Habilidade em tempo real 100% orientada a dados (zero turnos/BTA, todas as janelas em milissegundos e sqm).
/// </summary>
public sealed record SpatialSkillDefinition(
    string Id,
    string NameKey,
    string DescriptionKey,
    string PowerSourceId,
    PowerGrade Grade,
    SpatialTargetingMode Targeting,
    string ExhaustGroupId,
    string? TileMaskId,
    int RangeSqm,
    bool RequiresLineOfSight,
    int CooldownMs,
    int CastTimeMs,
    int ResourceCost,
    double HpPercentCost,
    IReadOnlyList<ActivationConditionSpec> Conditions,
    BindingVowConstraintSpec? BindingVow,
    IReadOnlyList<RealtimeEffectOperation> Effects,
    SkillVisualSpec Visual,
    int ImpactDelayMs = 0,
    IReadOnlyList<ComposableSkillPiece>? ComposablePieces = null,
    IReadOnlyList<string>? RequestedMechanics = null,
    SkillScope Scope = SkillScope.Tree,
    ItemRarity? TargetItemRarity = null,
    SkillChoreographySpec? Choreography = null,
    bool IsUnrestrictedZeroCooldown = false)
{
    public SkillTriggerKind GetPrimaryTriggerKind()
    {
        if (ComposablePieces is not null)
        {
            for (var i = 0; i < ComposablePieces.Count; i++)
            {
                var p = ComposablePieces[i];
                if (p.Kind == ComposablePieceKind.P01_TriggerAndGate &&
                    p.TriggerGate is { } tg &&
                    tg.Trigger != SkillTriggerKind.OnManualCast)
                {
                    return tg.Trigger;
                }
            }
        }
        return SkillTriggerKind.OnManualCast;
    }

    public bool IsPassiveActivation => GetPrimaryTriggerKind() != SkillTriggerKind.OnManualCast;

    public bool IsSustainedToggle => Choreography?.SustainedToggle is not null;
}

/// <summary>
/// Entrada declarativa de tabela de loot de monstros em dados.
/// </summary>
public sealed record MonsterLootEntryDefinition(
    string ItemTemplateId,
    double DropChance,
    int MinQuantity = 1,
    int MaxQuantity = 1);

/// <summary>
/// Template declarativo de criatura/inimigo para combate em tempo real no grid.
/// </summary>
public sealed record MonsterTemplateDefinition(
    string Id,
    string NameKey,
    int Level,
    int MaxHp,
    int StepDurationMs,
    int AttackIntervalMs,
    int PreferredRangeSqm,
    int AggroRadiusSqm,
    ushort SpriteOutfitId,
    byte FootprintW,
    byte FootprintH,
    IReadOnlyList<string> SkillIds,
    bool IsBoss = false,
    int LeashRadiusSqm = 14,
    int TelegraphLeadMs = 0,
    string? TelegraphSkillId = null,
    double FleeBelowHpPercent = 0.0,
    double TargetSwitchChance = 0.0,
    int MaxSummons = 0,
    ushort CorpseSpriteItemId = 2886,
    int MinGoldDrop = 5,
    int MaxGoldDrop = 25,
    IReadOnlyList<MonsterLootEntryDefinition>? LootTable = null,
    string DefenseMaterialTag = "flesh");
