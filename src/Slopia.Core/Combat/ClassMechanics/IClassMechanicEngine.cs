using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Combat.ClassMechanics;

/// <summary>
/// Estado determinístico em memória de um motor de classe durante uma batalha BTA.
/// </summary>
public sealed class ClassRuntimeState
{
    public required string ClassId { get; init; }
    public int Resource { get; set; }
    public int SecondaryCounter { get; set; }
    public int Stage { get; set; }
    public string Mode { get; set; } = string.Empty;
    public string? LastSkillId { get; set; }
    public ElementType? LastElement { get; set; }
    public int SnapshotHp { get; set; }
    public int SnapshotMp { get; set; }
    public int ChargesRemaining { get; set; }
    public bool FlagA { get; set; }
    public bool FlagB { get; set; }
    public string? TrackedTargetId { get; set; }
    public List<string> ActiveEntities { get; } = [];
    public Queue<string> CardOrSealQueue { get; } = new();
    public Dictionary<string, int> TargetMeters { get; } = new(StringComparer.Ordinal);
}

public sealed class ActionModifierContext
{
    public double DamageMultiplier { get; set; } = 1.0;
    public double MpCostMultiplier { get; set; } = 1.0;
    public double BonusCritChance { get; set; }
    public bool IgnoreShields { get; set; }
    public bool GuaranteedCrit { get; set; }
    public int BonusAtbAfterAction { get; set; }
}

public sealed class DamageInterceptContext
{
    public double IncomingDamageMultiplier { get; set; } = 1.0;
    public bool NegateHitCompletely { get; set; }
    public int CounterDamage { get; set; }
    public ElementType CounterElement { get; set; } = ElementType.Physical;
    public string? CounterLabel { get; set; }
    public int HealSelf { get; set; }
    public int RestoreSelfMp { get; set; }
    public int GrantSelfShield { get; set; }
}

/// <summary>
/// Motor dedicado de mecânicas de combate para uma classe específica do Slopia (1 motor dedicado por classe = 36 motores).
/// Cada motor implementa pelo menos 2 mecânicas stateful de combate (recurso/loop + subsistema tático/arena),
/// complementado por IWorldClassMechanic para a 3ª mecânica (gameplay fora de combate).
/// </summary>
public interface IClassMechanicEngine
{
    string ClassId { get; }
    string ResourceName { get; }
    int MaxResource { get; }

    void OnBattleStart(BattleState battle, CombatantState owner, ClassRuntimeState state, Random rng);
    double GetAtbSpeedMultiplier(BattleState battle, CombatantState owner, ClassRuntimeState state);
    void OnTurnStart(BattleState battle, CombatantState owner, ClassRuntimeState state, List<string> log, Random rng);
    void BeforeAction(BattleState battle, CombatantState owner, SkillDefinition? skill, CombatantState? target, ClassRuntimeState state, ActionModifierContext ctx, List<string> log, Random rng);
    void OnAfterDamage(BattleState battle, CombatantState owner, CombatantState target, int damageDealt, bool wasCrit, ElementType element, ClassRuntimeState state, List<string> log, Random rng);
    void OnDamaged(BattleState battle, CombatantState owner, CombatantState attacker, int incomingDamage, ElementType element, ClassRuntimeState state, DamageInterceptContext ctx, List<string> log, Random rng);
    void OnKill(BattleState battle, CombatantState owner, CombatantState victim, ClassRuntimeState state, List<string> log, Random rng);
    ClassHudSummaryDto GetHudSummary(CombatantState owner, ClassRuntimeState state);
}
