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
public enum SkillRarity : byte
{
    Comum = 0,
    Incomum = 1,
    Rara = 2,
    Epica = 3,
    Lendaria = 4,
    Mitica = 5,
    Anomalia = 6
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
    StealSkill,
    Summon,
    Transform,
    Execute,
    GainCharge,
    ConsumeCharge,
    DomainExpand,
    CounterStance,
    MarkTarget,
    CloneStrike,
    BloodPact,
    EquivalentExchange,
    ChainBounce,
    ManaBurn,
    ReflectShield,
    ArmorBreak,
    StatusDetonate,
    TimeRewind,
    SoulLink,
    GravityCrush,
    Overdrive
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

    // Summon / Transform / DomainExpand
    public string? SummonName { get; init; }
    public string? TransformName { get; init; }
    public string? DomainName { get; init; }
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
    public string VisualFx { get; init; } = string.Empty;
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
/// Escala determinística de habilidades por nível de evolução (Rank 1..MaxRank) da Teia de Habilidades.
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
            VisualFx = baseSkill.VisualFx,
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
            Multiplier = Math.Clamp(Math.Round(op.Multiplier * mult, 2), 0.35, 3.80),
            DamageType = op.DamageType,
            Element = op.Element,
            Amount = op.Amount > 0 ? op.Amount + (bonusSteps * 3) : 0,
            Percent = op.Op == EffectOp.StatMod
                ? Math.Clamp(Math.Round(op.Percent + (Math.Sign(op.Percent) * bonusSteps * 0.04), 2), -0.50, 0.65)
                : Math.Clamp(Math.Round(op.Percent + (bonusSteps * 0.04), 2), 0.0, 0.85),
            Flat = op.Flat > 0 ? op.Flat + (bonusSteps * 15) : 0,
            Status = op.Status,
            Chance = Math.Clamp(Math.Round(op.Chance + (bonusSteps * 0.06), 2), 0.10, 1.0),
            DurationTurns = Math.Clamp(op.DurationTurns + (bonusSteps >= 3 ? 1 : 0), 1, 6),
            Potency = Math.Clamp(Math.Round(op.Potency * mult, 2), 0.05, 0.65),
            DispelKind = op.DispelKind,
            Count = op.Count,
            Delta = scaledDelta,
            SummonName = op.SummonName,
            TransformName = op.TransformName,
            DomainName = op.DomainName
        };
    }
}

/// <summary>
/// Avaliador determinístico de força (Poder) de uma SkillDefinition para organizar
/// a árvore de habilidades do nível mais fraco até as Pedras Angulares e Anomalias.
/// </summary>
public static class SkillPowerEvaluator
{
    public static int CalculatePower(SkillDefinition skill)
    {
        var targetMult = skill.Target switch
        {
            SkillTarget.AllEnemies => 1.55,
            SkillTarget.AllAllies => 1.45,
            SkillTarget.SingleAlly => 1.05,
            SkillTarget.Self => 1.0,
            _ => 1.0
        };

        var total = 0.0;
        foreach (var op in skill.Effects)
        {
            total += ScoreOperation(op);
        }

        var score = skill.Kind == SkillKind.Passive ? total * 1.15 : total * targetMult;
        return Math.Max(10, (int)Math.Round(score));
    }

    private static double ScoreOperation(EffectOperation op) => op.Op switch
    {
        EffectOp.Damage => Math.Clamp(op.Multiplier, 0.25, 4.0) * 18.0,
        EffectOp.Execute => (Math.Clamp(op.Multiplier, 0.4, 4.0) * 20.0) + (Math.Clamp(op.Percent, 0.15, 0.60) * 24.0),
        EffectOp.Heal => Math.Clamp(op.Multiplier, 0.25, 3.5) * 16.5,
        EffectOp.Shield => Math.Clamp(op.Multiplier, 0.25, 3.0) * 15.0,
        EffectOp.Summon => 22.0 + (Math.Clamp(op.Multiplier, 0.4, 2.5) * 18.0) + (Math.Clamp(op.DurationTurns, 2, 6) * 3.0),
        EffectOp.Transform => 24.0 + (Math.Clamp(op.Percent, 0.15, 0.85) * 38.0) + (Math.Clamp(op.DurationTurns, 2, 6) * 3.5),
        EffectOp.StealSkill => 20.0 * Math.Clamp(op.Chance, 0.20, 1.0),
        EffectOp.Lifesteal => 16.0 * Math.Clamp(op.Percent, 0.10, 0.80),
        EffectOp.ApplyStatus => (op.Status is StatusEffectKind.Stop or StatusEffectKind.Stun ? 16.0 : 10.5) * Math.Clamp(op.Chance, 0.10, 1.0) * Math.Clamp(op.DurationTurns, 1, 5) * 0.55,
        EffectOp.AtbShift => Math.Abs(op.Delta) / 22.0,
        EffectOp.StatMod => Math.Abs(op.Percent) * 35.0 * Math.Clamp(op.DurationTurns, 1, 5) * 0.45,
        EffectOp.RestoreMp => Math.Clamp(op.Amount, 4, 80) * 0.45,
        EffectOp.Dispel => Math.Clamp(op.Count, 1, 3) * 8.0,
        EffectOp.ThreatMod => Math.Clamp(op.Flat, 10, 300) * 0.08,
        EffectOp.GainCharge => 10.0 + (Math.Clamp(op.Amount, 1, 3) * 5.0),
        EffectOp.ConsumeCharge => 16.0 + (Math.Clamp(op.Multiplier, 0.5, 4.0) * 20.0),
        EffectOp.DomainExpand => 26.0 + (Math.Clamp(op.DurationTurns, 2, 6) * 4.0) + (Math.Clamp(op.Potency, 0.10, 0.50) * 35.0),
        EffectOp.CounterStance => 18.0 + (Math.Clamp(op.Multiplier, 0.6, 3.0) * 14.0),
        EffectOp.MarkTarget => 14.0 + (Math.Clamp(op.Potency, 0.15, 0.50) * 30.0) + (Math.Clamp(op.DurationTurns, 2, 5) * 2.5),
        EffectOp.CloneStrike => Math.Clamp(op.Count, 2, 4) * Math.Clamp(op.Multiplier, 0.35, 2.2) * 14.0,
        EffectOp.BloodPact => 18.0 + (Math.Clamp(op.Multiplier, 0.6, 4.0) * 20.0),
        EffectOp.EquivalentExchange => 22.0 + (Math.Clamp(op.Multiplier, 0.5, 3.5) * 16.0),
        EffectOp.ChainBounce => Math.Clamp(op.Count, 2, 4) * Math.Clamp(op.Multiplier, 0.35, 2.5) * 13.5,
        EffectOp.ManaBurn => 16.0 + (Math.Clamp(op.Amount, 6, 60) * 0.45) + (Math.Clamp(op.Multiplier, 0.4, 2.5) * 12.0),
        EffectOp.ReflectShield => 18.0 + (Math.Clamp(op.Percent, 0.15, 0.60) * 32.0) + (Math.Clamp(op.DurationTurns, 2, 5) * 3.0),
        EffectOp.ArmorBreak => 16.0 + (Math.Clamp(op.Percent, 0.15, 0.45) * 35.0) + (Math.Clamp(op.Multiplier, 0.4, 2.5) * 12.0),
        EffectOp.StatusDetonate => 22.0 + (Math.Clamp(op.Multiplier, 0.5, 3.0) * 16.0),
        EffectOp.TimeRewind => 20.0 + (Math.Clamp(op.Percent, 0.15, 0.50) * 38.0),
        EffectOp.SoulLink => 20.0 + (Math.Clamp(op.Multiplier, 0.5, 3.0) * 15.0),
        EffectOp.GravityCrush => 20.0 + (Math.Clamp(op.Percent, 0.08, 0.25) * 90.0),
        EffectOp.Overdrive => 22.0 + (Math.Clamp(op.Percent, 0.12, 0.45) * 34.0),
        EffectOp.PassiveTrigger => Math.Clamp(op.Chance, 0.10, 1.0) * 1.1 * (op.TriggeredEffects?.Sum(ScoreOperation) ?? 12.0),
        _ => 10.0
    };
}
