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
    PassiveTrigger,
    StealSkill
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

/// <summary>
/// Escala determinística de habilidades por nível de upgrade (Rank 1..MaxRank) da Skill Tree estilo Hero Siege.
/// </summary>
public static class SkillRankScaler
{
    public static double RankPowerMultiplier(int rank) =>
        1.0 + (Math.Clamp(rank - 1, 0, 9) * 0.12);

    public static SkillDefinition ScaleForRank(SkillDefinition baseSkill, int rank)
    {
        var clampedRank = Math.Clamp(rank, 1, 10);
        if (clampedRank <= 1)
            return baseSkill;

        var mult = RankPowerMultiplier(clampedRank);
        var bonusSteps = clampedRank - 1;

        return new SkillDefinition
        {
            Id = baseSkill.Id,
            Name = baseSkill.Name,
            Description = baseSkill.Description,
            Kind = baseSkill.Kind,
            Target = baseSkill.Target,
            Element = baseSkill.Element,
            MpCost = baseSkill.Kind == SkillKind.Passive ? 0 : Math.Max(0, baseSkill.MpCost + bonusSteps),
            AtbCost = baseSkill.AtbCost,
            Effects = baseSkill.Effects.Select(e => ScaleOp(e, mult, bonusSteps)).ToList(),
            Tags = [.. baseSkill.Tags]
        };
    }

    private static EffectOperation ScaleOp(EffectOperation op, double mult, int bonusSteps)
    {
        if (op.Op == EffectOp.PassiveTrigger && op.TriggeredEffects is not null)
        {
            return new EffectOperation
            {
                Op = EffectOp.PassiveTrigger,
                TriggerEvent = op.TriggerEvent,
                Chance = Math.Clamp(Math.Round(op.Chance + (bonusSteps * 0.05), 2), 0.10, 0.90),
                TriggeredEffects = op.TriggeredEffects.Select(sub => ScaleOp(sub, mult, bonusSteps)).ToList()
            };
        }

        var scaledDelta = op.Delta == 0
            ? 0
            : Math.Clamp(op.Delta + (Math.Sign(op.Delta) * bonusSteps * 25), -500, 500);

        return new EffectOperation
        {
            Op = op.Op,
            ScalingStat = op.ScalingStat,
            Multiplier = Math.Clamp(Math.Round(op.Multiplier * mult, 2), 0.35, 3.40),
            DamageType = op.DamageType,
            Element = op.Element,
            Amount = op.Amount > 0 ? op.Amount + (bonusSteps * 3) : 0,
            Percent = op.Op == EffectOp.StatMod
                ? Math.Clamp(Math.Round(op.Percent + (Math.Sign(op.Percent) * bonusSteps * 0.04), 2), -0.50, 0.60)
                : Math.Clamp(Math.Round(op.Percent + (bonusSteps * 0.04), 2), 0.0, 0.65),
            Flat = op.Flat > 0 ? op.Flat + (bonusSteps * 15) : 0,
            Status = op.Status,
            Chance = Math.Clamp(Math.Round(op.Chance + (bonusSteps * 0.06), 2), 0.10, 1.0),
            DurationTurns = Math.Clamp(op.DurationTurns + (bonusSteps >= 3 ? 1 : 0), 1, 5),
            Potency = Math.Clamp(Math.Round(op.Potency * mult, 2), 0.05, 0.60),
            DispelKind = op.DispelKind,
            Count = op.Count,
            Delta = scaledDelta
        };
    }
}
