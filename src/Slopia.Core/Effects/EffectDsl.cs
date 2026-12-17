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
public enum DomainRuleKind : byte
{
    Standard = 0,
    GuaranteedHitSlash = 1,
    SensoryOverload = 2,
    BladeBarrage = 3,
    ConquerorPressure = 4,
    AlchemyMatrix = 5,
    AntiMagicZone = 6,
    TimeFreeze = 7,
    ShadowMonarch = 8,
    PsychicGravity = 9,
    SacredSanctuary = 10
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DomainArenaTheme : byte
{
    Arcane = 0,
    CosmicVoid = 1,
    CrimsonShrine = 2,
    BladeField = 3,
    ShadowThrone = 4,
    GoldenSanctuary = 5,
    AlchemyCircle = 6,
    FrozenClock = 7,
    ConquerorStorm = 8,
    AntiMagicAbyss = 9,
    PsychicVortex = 10,
    MoonlightGarden = 11
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeityAspect : byte
{
    Sun = 0,
    Mercy = 1,
    Storm = 2,
    Aegis = 3,
    Eclipse = 4,
    War = 5
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TrapKind : byte
{
    MirrorForce = 0,
    StunSnare = 1,
    CounterExplosion = 2,
    DrainSeal = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CaptureMode : byte
{
    None = 0,
    Beast = 1,
    Shadow = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BindingVowKind : byte
{
    NoHealDoublePower = 0,
    GlassCannonOverclock = 1,
    MartyrShield = 2,
    AbsoluteExecution = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ComboRole : byte
{
    Core = 0,
    Setup = 1,
    Amplifier = 2,
    Finisher = 3,
    Bridge = 4,
    Keystone = 5
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PhenomenonTag : byte
{
    Gravidade = 0,
    Espelho = 1,
    Sangue = 2,
    Tempo = 3,
    Sombra = 4,
    Chama = 5,
    Som = 6,
    Corte = 7,
    Vazio = 8,
    Cristal = 9,
    Trovao = 10,
    Veneno = 11
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SkillConditionKind : byte
{
    None = 0,
    TargetMarked = 1,
    TargetHasComboTag = 2,
    TargetHasAnyDebuff = 3,
    TargetHasBurnOrPoison = 4,
    TargetHasShield = 5,
    TargetBelow50Hp = 6,
    TargetBelow30Hp = 7,
    TargetAbove80Hp = 8,
    TargetChannelingTelegraph = 9,
    SelfBelow50Hp = 10,
    SelfHasShield = 11,
    SelfClassResourceAtLeast = 12,
    SelfInnateStacksAtLeast = 13,
    SelfInClassMode = 14,
    DomainActiveAlly = 15,
    DomainActiveEnemy = 16,
    AllyCountAtLeast = 17,
    EnemyCountAtLeast = 18,
    LastActionWasSetup = 19,
    InSubterraneanOrDungeon = 20
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SkillMutatorKind : byte
{
    None = 0,
    ConvertElement = 1,
    PayWithHpInsteadOfMp = 2,
    BonusCritOnMarked = 3,
    RefundMpOnKill = 4,
    SpreadDebuffOnKill = 5,
    AtbAdvanceOnSetup = 6,
    IgnoreShields = 7,
    EchoAtHalfPower = 8,
    ShareBuffWithLowestHpAlly = 9,
    TriggerClassMechanicTwice = 10,
    ReduceFieldAbilityCooldownOnKill = 11,
    ExtendDomainOnCrit = 12,
    DetonateTrapImmediately = 13,
    ConvertOverhealToShield = 14,
    DoublePhenomenonSeed = 15,
    StealAtbOnHit = 16,
    ArmorShredOnMultiHit = 17,
    GlassCannonBonus = 18
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorldSkillModKind : byte
{
    None = 0,
    FieldCooldownReduction = 1,
    StealthAggroReduction = 2,
    RadarRangeBonus = 3,
    MoveSpeedBonus = 4,
    ShopDiscountBonus = 5,
    LootGoldBonus = 6,
    TrapDisarmYield = 7,
    WaystoneCostReduction = 8,
    AmbushAtbBonus = 9,
    FleeChanceBonus = 10,
    OverworldPartyRegen = 11,
    ChestBonusLoot = 12,
    InteractRangeBonus = 13,
    DeathPenaltyReduction = 14,
    FieldRangeBonus = 15,
    CaptureBonusChance = 16
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClassResourceActionKind : byte
{
    Generate = 0,
    SpendUpTo = 1,
    Overcharge = 2,
    TransferToAlly = 3,
    ConvertToShield = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ResourceConvertKind : byte
{
    HpToMp = 0,
    MpToShield = 1,
    ShieldToDamage = 2,
    ClassResourceToAtb = 3,
    DebuffsToCharges = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum KeystoneRuleKind : byte
{
    None = 0,
    CritsGrantShield = 1,
    SetupSkillsZeroMpOnModeShift = 2,
    KillPassivesOnArmorBreak = 3,
    OverhealBecomesShield = 4,
    InnateTriggersAtHalfThreshold = 5,
    MultiHitShredsDefense = 6,
    DomainExtendsOnKill = 7,
    PhenomenonDoubleResonance = 8,
    ReflectAppliesBurn = 9,
    LowHpAutoOverdrive = 10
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
    Overdrive,
    CaptureMonster,
    SummonCaptured,
    DivineIntervention,
    SetTrap,
    DomainBreak,
    DelayedJudgment,
    BindingVow,
    AdaptiveWheel,
    FateSwap,
    EchoLoop,
    PhaseShiftRule,
    // Effect DSL v6 (+15 operações: 58 operações determinísticas totais)
    MultiHit,
    ComboTagApply,
    ComboTagConsume,
    ConditionalBranch,
    ClassResourceOp,
    ClassModeShift,
    ResourceConvert,
    DelayTrigger,
    AllyLinkBuff,
    TargetDisplace,
    StealBuff,
    OverworldSkillMod,
    PhenomenonSeed,
    InnatePulse,
    KeystoneRuleMod
}

/// <summary>
/// Operação atômica da Effect DSL v6 (58 operações executáveis determinísticas pelo servidor).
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

    // PassiveTrigger / ConditionalBranch / DelayTrigger / ComboTagConsume
    public PassiveTriggerEvent TriggerEvent { get; init; } = PassiveTriggerEvent.OnHit;
    public List<EffectOperation>? TriggeredEffects { get; init; }

    // Summon / Transform / DomainExpand
    public string? SummonName { get; init; }
    public string? TransformName { get; init; }
    public string? DomainName { get; init; }
    public DomainRuleKind DomainRule { get; init; } = DomainRuleKind.Standard;
    public DomainArenaTheme ArenaTheme { get; init; } = DomainArenaTheme.Arcane;

    // DivineIntervention / SetTrap / CaptureMonster / SummonCaptured
    public DeityAspect DeityAspect { get; init; } = DeityAspect.Sun;
    public string? DeityName { get; init; }
    public TrapKind TrapKind { get; init; } = TrapKind.MirrorForce;
    public string? TrapName { get; init; }
    public CaptureMode CaptureMode { get; init; } = CaptureMode.None;

    // Mecânicas Complexas de Alta Raridade (DelayedJudgment / BindingVow / AdaptiveWheel / FateSwap / EchoLoop / PhaseShiftRule)
    public BindingVowKind VowKind { get; init; } = BindingVowKind.NoHealDoublePower;
    public string? SealName { get; init; }

    // Effect DSL v6: Combos, Condições, Mutadores, Mecânicas de Classe, Gameplay Overworld, Fenômenos & Keystones
    public int HitCount { get; init; } = 2;
    public string? ComboTag { get; init; }
    public SkillConditionKind Condition { get; init; } = SkillConditionKind.None;
    public SkillMutatorKind Mutator { get; init; } = SkillMutatorKind.None;
    public int DelayTurns { get; init; } = 1;
    public PhenomenonTag Phenomenon { get; init; } = PhenomenonTag.Corte;
    public WorldSkillModKind WorldModKind { get; init; } = WorldSkillModKind.None;
    public double WorldModValue { get; init; }
    public ClassResourceActionKind ClassResourceAction { get; init; } = ClassResourceActionKind.Generate;
    public string? ClassModeId { get; init; }
    public ResourceConvertKind ConvertKind { get; init; } = ResourceConvertKind.HpToMp;
    public KeystoneRuleKind KeystoneRule { get; init; } = KeystoneRuleKind.None;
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
    public SkillVisualBlueprint? Visual { get; set; }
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
            Visual = baseSkill.Visual,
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
            DomainName = op.DomainName,
            DomainRule = op.DomainRule,
            ArenaTheme = op.ArenaTheme,
            DeityAspect = op.DeityAspect,
            DeityName = op.DeityName,
            TrapKind = op.TrapKind,
            TrapName = op.TrapName,
            CaptureMode = op.CaptureMode,
            VowKind = op.VowKind,
            SealName = op.SealName,
            HitCount = op.HitCount,
            ComboTag = op.ComboTag,
            Condition = op.Condition,
            Mutator = op.Mutator,
            DelayTurns = op.DelayTurns,
            Phenomenon = op.Phenomenon,
            WorldModKind = op.WorldModKind,
            WorldModValue = op.WorldModValue > 0 ? Math.Round(op.WorldModValue * mult, 2) : 0,
            ClassResourceAction = op.ClassResourceAction,
            ClassModeId = op.ClassModeId,
            ConvertKind = op.ConvertKind,
            KeystoneRule = op.KeystoneRule,
            TriggeredEffects = op.TriggeredEffects?.Select(sub => ScaleOp(sub, mult, bonusSteps)).ToList()
        };
    }
}

/// <summary>
/// Avaliador determinístico de UNICIDADE E COMPLEXIDADE MECÂNICA de uma habilidade.
/// A RARIDADE (Comum → Anomalia) depende exclusivamente da unicidade/complexidade dos efeitos,
/// NÃO da força bruta! Uma skill utilitária ou tática super única pode ser Épica/Lendária/Mítica
/// mesmo com baixo poder bruto e nível baixo de desbloqueio.
/// </summary>
public static class SkillComplexityEvaluator
{
    public static int CalculateComplexity(SkillDefinition skill)
    {
        if (skill.Effects.Count == 0)
            return 4;

        var total = 0.0;
        var distinctOps = new HashSet<EffectOp>();

        foreach (var op in skill.Effects)
        {
            distinctOps.Add(op.Op);
            total += ScoreOperationComplexity(op);
        }

        // Bônus por sinergia multi-operação (efeitos compostos distintos elevam complexidade!)
        if (distinctOps.Count == 2)
            total += 5.0;
        else if (distinctOps.Count >= 3)
            total += 16.0;

        // Skills assinatura icônicas, ligadas à Individualidade ou que alteram regras de arena têm unicidade adicional
        if (skill.Tags.Any(t => t.Equals("assinatura", StringComparison.OrdinalIgnoreCase) || t.Equals("canonica", StringComparison.OrdinalIgnoreCase)))
            total += 4.0;
        if (skill.Tags.Any(t => t.Equals("individualidade", StringComparison.OrdinalIgnoreCase) || t.Equals("ponte", StringComparison.OrdinalIgnoreCase)))
            total += 12.0;

        if (skill.Kind == SkillKind.Passive)
            total += 2.0;

        return Math.Clamp((int)Math.Round(total), 4, 150);
    }

    public static SkillRarity DetermineRarity(SkillDefinition skill, bool isAnomaly = false)
    {
        if (isAnomaly || skill.Tags.Any(t => t.Equals("anomalia", StringComparison.OrdinalIgnoreCase)))
            return SkillRarity.Anomalia;

        var c = CalculateComplexity(skill);
        return c switch
        {
            >= 110 => SkillRarity.Mitica,
            >= 86 => SkillRarity.Lendaria,
            >= 44 => SkillRarity.Epica,
            >= 26 => SkillRarity.Rara,
            >= 14 => SkillRarity.Incomum,
            _ => SkillRarity.Comum
        };
    }

    private static double ScoreOperationComplexity(EffectOperation op) => op.Op switch
    {
        // Efeitos básicos / poder bruto puro -> baixa complexidade (Comum/Incomum mesmo com dano altíssimo!)
        EffectOp.Damage => 6.0,
        EffectOp.Heal => 7.0,
        EffectOp.Shield => 8.0,
        EffectOp.RestoreMp => 8.0,
        EffectOp.ThreatMod => 9.0,
        EffectOp.Lifesteal => 9.0,
        EffectOp.StatMod => 14.0,
        EffectOp.AtbShift => 14.0,
        EffectOp.Dispel => 15.0,
        EffectOp.ApplyStatus => op.Status is StatusEffectKind.Stop ? 26.0 : (op.Status is StatusEffectKind.Stun or StatusEffectKind.Silence ? 17.0 : 10.0),

        // Efeitos táticos / interativos -> complexidade média (Rara)
        EffectOp.GainCharge => 15.0,
        EffectOp.MarkTarget => 26.0,
        EffectOp.ArmorBreak => 26.0,
        EffectOp.ManaBurn => 27.0,
        EffectOp.Execute => 27.0,
        EffectOp.ChainBounce => 28.0,
        EffectOp.CloneStrike => 28.0,
        EffectOp.CounterStance => 30.0,
        EffectOp.ReflectShield => 30.0,
        EffectOp.ConsumeCharge => 28.0,
        EffectOp.StatusDetonate => 32.0,

        // Efeitos únicos / imersivos de classe -> alta complexidade (Épica)
        EffectOp.BloodPact => 35.0,
        EffectOp.Overdrive => 34.0,
        EffectOp.SoulLink => 38.0,
        EffectOp.EquivalentExchange => 44.0,
        EffectOp.Summon => 42.0,
        EffectOp.SetTrap => 46.0,
        EffectOp.CaptureMonster => 48.0,
        EffectOp.SummonCaptured => 46.0,
        EffectOp.StealSkill => 48.0,
        EffectOp.DomainBreak => 46.0,

        // Efeitos que transformam o personagem, o tempo ou as regras/arena do combate -> Épica / Lendária (se combinados)!
        EffectOp.GravityCrush => 42.0,
        EffectOp.TimeRewind => 44.0,
        EffectOp.Transform => 46.0,
        EffectOp.DivineIntervention => 54.0,
        EffectOp.DomainExpand => op.DomainRule != DomainRuleKind.Standard ? 58.0 : 46.0,

        // Mecânicas avançadas de altíssima complexidade (máquinas de estado, votos bilaterais, adaptação, inversão causal, eco recursivo e paradoxo condicional!) -> Lendária / Mítica!
        EffectOp.DelayedJudgment => 82.0,
        EffectOp.BindingVow => 84.0,
        EffectOp.AdaptiveWheel => 86.0,
        EffectOp.FateSwap => 88.0,
        EffectOp.EchoLoop => 82.0,
        EffectOp.PhaseShiftRule => 92.0,

        // Effect DSL v6: Combos, Condições, Mutadores, Mecânicas de Classe, Gameplay Overworld, Fenômenos & Keystones
        EffectOp.MultiHit => 18.0 + (op.Mutator != SkillMutatorKind.None ? 10.0 : 0.0),
        EffectOp.ComboTagApply => 20.0 + (op.Mutator != SkillMutatorKind.None ? 8.0 : 0.0),
        EffectOp.ComboTagConsume => 38.0 + (op.TriggeredEffects?.Sum(ScoreOperationComplexity) ?? 0.0) * 0.45,
        EffectOp.ConditionalBranch => 32.0 + (op.Condition != SkillConditionKind.None ? 10.0 : 0.0) + (op.TriggeredEffects?.Sum(ScoreOperationComplexity) ?? 8.0) * 0.55,
        EffectOp.ClassResourceOp => 26.0,
        EffectOp.ClassModeShift => 36.0,
        EffectOp.ResourceConvert => 40.0,
        EffectOp.DelayTrigger => 42.0 + (op.TriggeredEffects?.Sum(ScoreOperationComplexity) ?? 8.0) * 0.50,
        EffectOp.AllyLinkBuff => 38.0,
        EffectOp.TargetDisplace => 28.0,
        EffectOp.StealBuff => 42.0,
        EffectOp.OverworldSkillMod => 30.0,
        EffectOp.PhenomenonSeed => 34.0,
        EffectOp.InnatePulse => 54.0,
        EffectOp.KeystoneRuleMod => 88.0,

        EffectOp.PassiveTrigger => 4.0 + (op.TriggeredEffects?.Sum(ScoreOperationComplexity) ?? 6.0) * 0.95,
        _ => 8.0
    };
}

/// <summary>
/// Avaliador determinístico de FORÇA BRUTA (capacidade real de vencer combates) de uma SkillDefinition.
/// Define o NÍVEL DE DESBLOQUEIO (RequiredLevel 1..98) independentemente da raridade!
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

        var score = skill.Kind == SkillKind.Passive ? total * 1.20 : total * targetMult;
        return Math.Max(10, (int)Math.Round(score));
    }

    /// <summary>
    /// Mapeia o poder bruto (capacidade de vencer combates) diretamente para o nível de desbloqueio (1..98).
    /// - Poder baixo (<= 40): Lv 1..25 (mesmo se for Épica/Lendária por efeito exótico!)
    /// - Poder médio (41..75): Lv 26..65
    /// - Poder altíssimo (76..104+): Lv 66..98 (mesmo se for Comum de dano bruto puro!)
    /// </summary>
    public static int DetermineRequiredLevel(int powerRating)
    {
        if (powerRating <= 18) return 1;
        if (powerRating <= 22) return 3;
        var scaled = (int)Math.Round((powerRating - 18) * 1.15);
        return Math.Clamp(scaled, 1, 98);
    }

    private static double ScoreOperation(EffectOperation op) => op.Op switch
    {
        EffectOp.Damage => Math.Clamp(op.Multiplier, 0.25, 4.5) * 18.5,
        EffectOp.Execute => (Math.Clamp(op.Multiplier, 0.4, 4.2) * 20.0) + (Math.Clamp(op.Percent, 0.15, 0.60) * 24.0),
        EffectOp.Heal => Math.Clamp(op.Multiplier, 0.25, 3.8) * 16.5,
        EffectOp.Shield => Math.Clamp(op.Multiplier, 0.25, 3.5) * 15.0,
        EffectOp.Summon => 14.0 + (Math.Clamp(op.Multiplier, 0.4, 2.5) * 18.0) + (Math.Clamp(op.DurationTurns, 2, 6) * 2.5),
        EffectOp.SummonCaptured => 14.0 + (Math.Clamp(op.Multiplier, 0.4, 2.5) * 19.0) + (Math.Clamp(op.DurationTurns, 2, 6) * 2.5),
        EffectOp.Transform => 18.0 + (Math.Clamp(op.Percent, 0.15, 0.85) * 38.0) + (Math.Clamp(op.DurationTurns, 2, 6) * 3.0),
        EffectOp.StealSkill => 14.0 * Math.Clamp(op.Chance, 0.20, 1.0),
        EffectOp.CaptureMonster => 12.0 + (Math.Clamp(op.Chance, 0.20, 1.0) * 10.0),
        EffectOp.Lifesteal => 16.0 * Math.Clamp(op.Percent, 0.10, 0.80),
        EffectOp.ApplyStatus => (op.Status is StatusEffectKind.Stop or StatusEffectKind.Stun ? 16.0 : 10.5) * Math.Clamp(op.Chance, 0.10, 1.0) * Math.Clamp(op.DurationTurns, 1, 5) * 0.55,
        EffectOp.AtbShift => Math.Abs(op.Delta) / 22.0,
        EffectOp.StatMod => Math.Abs(op.Percent) * 35.0 * Math.Clamp(op.DurationTurns, 1, 5) * 0.45,
        EffectOp.RestoreMp => Math.Clamp(op.Amount, 4, 80) * 0.45,
        EffectOp.Dispel => Math.Clamp(op.Count, 1, 3) * 8.0,
        EffectOp.ThreatMod => Math.Clamp(op.Flat, 10, 300) * 0.08,
        EffectOp.GainCharge => 8.0 + (Math.Clamp(op.Amount, 1, 3) * 4.5),
        EffectOp.ConsumeCharge => 14.0 + (Math.Clamp(op.Multiplier, 0.5, 4.2) * 20.0),
        EffectOp.DomainExpand => 16.0 + (Math.Clamp(op.DurationTurns, 2, 6) * 3.5) + (Math.Clamp(op.Potency, 0.10, 0.50) * 42.0),
        EffectOp.DomainBreak => 14.0 + (Math.Clamp(op.Multiplier, 0.5, 3.5) * 17.0),
        EffectOp.DivineIntervention => 18.0 + (Math.Clamp(op.Multiplier, 0.5, 3.5) * 20.0),
        EffectOp.SetTrap => 12.0 + (Math.Clamp(op.Multiplier, 0.5, 3.2) * 14.0),
        EffectOp.CounterStance => 14.0 + (Math.Clamp(op.Multiplier, 0.6, 3.2) * 14.0),
        EffectOp.MarkTarget => 11.0 + (Math.Clamp(op.Potency, 0.15, 0.50) * 28.0) + (Math.Clamp(op.DurationTurns, 2, 5) * 2.0),
        EffectOp.CloneStrike => Math.Clamp(op.Count, 2, 5) * Math.Clamp(op.Multiplier, 0.35, 2.2) * 14.0,
        EffectOp.BloodPact => 16.0 + (Math.Clamp(op.Multiplier, 0.6, 4.2) * 20.0),
        EffectOp.EquivalentExchange => 16.0 + (Math.Clamp(op.Multiplier, 0.5, 3.5) * 16.0),
        EffectOp.ChainBounce => Math.Clamp(op.Count, 2, 5) * Math.Clamp(op.Multiplier, 0.35, 2.5) * 13.5,
        EffectOp.ManaBurn => 14.0 + (Math.Clamp(op.Amount, 6, 60) * 0.45) + (Math.Clamp(op.Multiplier, 0.4, 2.5) * 12.0),
        EffectOp.ReflectShield => 15.0 + (Math.Clamp(op.Percent, 0.15, 0.60) * 32.0) + (Math.Clamp(op.DurationTurns, 2, 5) * 3.0),
        EffectOp.ArmorBreak => 14.0 + (Math.Clamp(op.Percent, 0.15, 0.45) * 35.0) + (Math.Clamp(op.Multiplier, 0.4, 2.5) * 12.0),
        EffectOp.StatusDetonate => 18.0 + (Math.Clamp(op.Multiplier, 0.5, 3.2) * 16.0),
        EffectOp.TimeRewind => 16.0 + (Math.Clamp(op.Percent, 0.15, 0.50) * 38.0),
        EffectOp.SoulLink => 16.0 + (Math.Clamp(op.Multiplier, 0.5, 3.0) * 15.0),
        EffectOp.GravityCrush => 18.0 + (Math.Clamp(op.Percent, 0.08, 0.25) * 90.0),
        EffectOp.Overdrive => 18.0 + (Math.Clamp(op.Percent, 0.12, 0.45) * 34.0),
        EffectOp.DelayedJudgment => 16.0 + (Math.Clamp(op.Percent, 0.30, 1.0) * 34.0) + (Math.Clamp(op.Multiplier, 0.4, 2.5) * 14.0),
        EffectOp.BindingVow => 18.0 + (Math.Clamp(op.DurationTurns, 2, 5) * 6.0) + (Math.Clamp(op.Potency, 0.15, 0.60) * 38.0),
        EffectOp.AdaptiveWheel => 18.0 + (Math.Clamp(op.DurationTurns, 2, 6) * 5.5) + (Math.Clamp(op.Percent, 0.25, 0.60) * 30.0),
        EffectOp.FateSwap => 16.0 + (Math.Clamp(op.Percent, 0.20, 0.65) * 35.0) + (Math.Clamp(op.Multiplier, 0.4, 2.5) * 12.0),
        EffectOp.EchoLoop => 16.0 + (Math.Clamp(op.Percent, 0.35, 0.85) * 38.0) + (Math.Clamp(op.DurationTurns, 1, 4) * 5.0),
        EffectOp.PhaseShiftRule => 20.0 + (Math.Clamp(op.Multiplier, 0.5, 3.0) * 19.0) + (Math.Clamp(op.Percent, 0.12, 0.35) * 45.0),
        EffectOp.MultiHit => Math.Clamp(op.HitCount, 2, 4) * Math.Clamp(op.Multiplier, 0.30, 1.8) * 14.5,
        EffectOp.ComboTagApply => 10.0 + (Math.Clamp(op.DurationTurns, 1, 4) * 2.5),
        EffectOp.ComboTagConsume => 16.0 + (Math.Clamp(op.Multiplier, 0.4, 3.5) * 16.0) + ((op.TriggeredEffects?.Sum(ScoreOperation) ?? 0.0) * 0.50),
        EffectOp.ConditionalBranch => 12.0 + ((op.TriggeredEffects?.Sum(ScoreOperation) ?? 12.0) * 0.72),
        EffectOp.ClassResourceOp => 12.0 + (Math.Clamp(op.Amount, 1, 4) * 3.5),
        EffectOp.ClassModeShift => 14.0 + (Math.Clamp(op.DurationTurns, 2, 5) * 3.0),
        EffectOp.ResourceConvert => 15.0 + (Math.Clamp(op.Percent, 0.15, 0.60) * 26.0),
        EffectOp.DelayTrigger => 13.0 + ((op.TriggeredEffects?.Sum(ScoreOperation) ?? 14.0) * 0.78),
        EffectOp.AllyLinkBuff => 15.0 + (Math.Clamp(op.DurationTurns, 2, 5) * 3.5),
        EffectOp.TargetDisplace => 12.0 + (Math.Abs(op.Delta) / 25.0),
        EffectOp.StealBuff => 15.0 + (Math.Clamp(op.Count, 1, 2) * 8.0),
        EffectOp.OverworldSkillMod => 12.0,
        EffectOp.PhenomenonSeed => 13.0 + (Math.Clamp(op.DurationTurns, 2, 5) * 2.0),
        EffectOp.InnatePulse => 18.0 + (Math.Clamp(op.Amount, 1, 3) * 5.0),
        EffectOp.KeystoneRuleMod => 22.0,
        EffectOp.PassiveTrigger => Math.Clamp(op.Chance, 0.15, 1.0) * 1.15 * (op.TriggeredEffects?.Sum(ScoreOperation) ?? 12.0),
        _ => 10.0
    };
}
