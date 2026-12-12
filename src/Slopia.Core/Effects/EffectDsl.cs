using System.Text.Json.Serialization;

namespace Slopia.Core.Effects;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StatKind : byte
{
    Str,
    Vit,
    Mag,
    Spr,
    Dex,
    Lck
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SkillKind : byte
{
    Active,
    Passive
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SkillTarget : byte
{
    SingleEnemy,
    AllEnemies,
    Self,
    SingleAlly,
    AllAllies
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DamageType : byte
{
    Physical,
    Magical
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ElementType : byte
{
    Physical,
    Fire,
    Ice,
    Lightning,
    Arcane,
    Holy,
    Shadow,
    Poison
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StatusEffectKind : byte
{
    Haste,
    Slow,
    Stop,
    Poison,
    Burn,
    Regen,
    Barrier,
    MBarrier,
    Silence,
    Blind,
    Stun
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PassiveTriggerEvent : byte
{
    OnHit,
    OnCrit,
    OnDamaged,
    OnKill,
    OnTurnStart
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EffectOp : byte
{
    Damage,
    Heal,
    RestoreMp,
    ApplyStatus,
    Dispel,
    Lifesteal,
    AtbShift,
    Shield,
    StatMod,
    ThreatMod,
    PassiveTrigger
}

/// <summary>
/// Operação atômica da Effect DSL v1 (mesmo formato que a IA local produzirá na Fase 3).
/// </summary>
public sealed class EffectOperation
{
    public EffectOp Op { get; init; }
    public StatKind ScalingStat { get; init; } = StatKind.Str;
    public double Multiplier { get; init; } = 1.0;
    public DamageType DamageType { get; init; } = DamageType.Physical;
    public ElementType Element { get; init; } = ElementType.Physical;

    // RestoreMp / Lifesteal / StatMod / ThreatMod
    public int Amount { get; init; }
    public double Percent { get; init; }
    public int Flat { get; init; }

    // ApplyStatus / Shield / StatMod
    public StatusEffectKind Status { get; init; } = StatusEffectKind.Burn;
    public double Chance { get; init; } = 1.0;
    public int DurationTurns { get; init; } = 2;
    public double Potency { get; init; } = 0.15;

    // Dispel ("buff" | "debuff")
    public string DispelKind { get; init; } = "debuff";
    public int Count { get; init; } = 1;

    // AtbShift (-500 .. +500)
    public int Delta { get; init; }

    // PassiveTrigger
    public PassiveTriggerEvent TriggerEvent { get; init; } = PassiveTriggerEvent.OnHit;
    public List<EffectOperation>? TriggeredEffects { get; init; }
}

/// <summary>
/// Definição completa de uma habilidade (de classe, item ou monstro) na Effect DSL v1.
/// </summary>
public sealed class SkillDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public SkillKind Kind { get; init; } = SkillKind.Active;
    public SkillTarget Target { get; init; } = SkillTarget.SingleEnemy;
    public ElementType Element { get; init; } = ElementType.Physical;
    public int MpCost { get; init; }
    public int AtbCost { get; init; } = 1000;
    public List<EffectOperation> Effects { get; init; } = [];
    public List<string> Tags { get; init; } = [];
}

/// <summary>
/// Instância ativa de um status ou modificador em combate BTA.
/// </summary>
public sealed class ActiveStatusEffect
{
    public StatusEffectKind Kind { get; init; }
    public int RemainingTurns { get; set; }
    public double Potency { get; init; }
    public StatKind? ModStat { get; init; }
    public double StatPercent { get; init; }
}
