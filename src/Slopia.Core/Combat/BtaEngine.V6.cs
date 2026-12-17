using Slopia.Core.Combat.ClassMechanics;
using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Combat;

public static partial class BtaEngine
{
    public static void InitializeBattleV6(BattleState battle, Random? rng = null)
    {
        var effectiveRng = rng ?? new Random((int)(battle.Tick + 101));
        foreach (var c in battle.Combatants)
        {
            InitializeCombatantV6(battle, c, effectiveRng);
        }
    }

    private static IEnumerable<(IClassMechanicEngine Engine, ClassRuntimeState State)> EnumerateClassEngines(CombatantState c)
    {
        foreach (var (cid, st) in c.ClassStates)
        {
            var eng = ClassMechanicRegistry.GetOrNull(cid);
            if (eng is not null)
                yield return (eng, st);
        }
    }

    private static void InitializeCombatantV6(BattleState battle, CombatantState c, Random? rng = null)
    {
        var effectiveRng = rng ?? new Random((int)(battle.Tick + 101));
        // Inicializa motores dedicados de classe (Nascença + Especializada, ou ClassId legado)
        var classIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(c.BirthClassId)) classIds.Add(c.BirthClassId);
        if (!string.IsNullOrWhiteSpace(c.SpecializedClassId)) classIds.Add(c.SpecializedClassId);
        if (classIds.Count == 0 && !string.IsNullOrWhiteSpace(c.ClassId)) classIds.Add(c.ClassId);

        foreach (var cid in classIds)
        {
            var eng = ClassMechanicRegistry.GetOrNull(cid);
            if (eng is null) continue;
            if (!c.ClassStates.ContainsKey(cid))
            {
                var st = new ClassRuntimeState { ClassId = cid };
                c.ClassStates[cid] = st;
                eng.OnBattleStart(battle, c, st, effectiveRng);
            }
        }

        // Ativa Keystones provenientes de skills passivas
        foreach (var skill in c.Skills.Where(s => s.Kind == SkillKind.Passive))
        {
            foreach (var op in skill.Effects)
            {
                if (op.Op == EffectOp.KeystoneRuleMod && op.KeystoneRule != KeystoneRuleKind.None)
                    c.ActiveKeystones.Add(op.KeystoneRule);
                if (op.Op == EffectOp.PassiveTrigger && op.TriggeredEffects is not null)
                {
                    foreach (var sub in op.TriggeredEffects.Where(t => t.Op == EffectOp.KeystoneRuleMod && t.KeystoneRule != KeystoneRuleKind.None))
                        c.ActiveKeystones.Add(sub.KeystoneRule);
                }
            }
        }

        if (c.BuildVows.Count > 0)
        {
            var initialInnateBonus = 0;
            foreach (var vowId in c.BuildVows)
            {
                var vow = BuildBindingVowCatalog.GetRequired(vowId);
                initialInnateBonus += vow.InitialInnateStacksBonus;
                if (vowId == BuildBindingVowId.SoloVanguard)
                    c.Threat *= 1.40;
                if (vow.RevealInnateTurnOne && battle.IsPvp && c.Innate is not null)
                {
                    battle.RevealPvpFact(c.Id, "name");
                    battle.RevealPvpFact(c.Id, "resource");
                    battle.RevealPvpFact(c.Id, "payoff");
                    battle.RevealPvpFact(c.Id, "phenomenon");
                }
            }

            if (c.Innate is not null && initialInnateBonus > 0 && c.InnateStacks == 0)
            {
                c.InnateStacks = Math.Min(GetEffectiveInnateMaxStacks(c), initialInnateBonus);
            }
        }
    }

    private static double GetClassEnginesAtbMultiplier(BattleState battle, CombatantState c)
    {
        var mult = 1.0;
        foreach (var (eng, st) in EnumerateClassEngines(c))
            mult *= eng.GetAtbSpeedMultiplier(battle, c, st);
        return Math.Clamp(mult, 0.50, 1.85);
    }

    private static void InvokeClassEnginesTurnStart(BattleState battle, CombatantState actor, Random rng, List<string> tickEvents)
    {
        foreach (var (eng, st) in EnumerateClassEngines(actor))
        {
            var beforeCount = tickEvents.Count;
            eng.OnTurnStart(battle, actor, st, tickEvents, rng);
            for (var i = beforeCount; i < tickEvents.Count; i++)
                battle.AddLog(tickEvents[i]);
        }
    }

    private static ActionModifierContext InvokeClassEnginesBeforeAction(
        BattleState battle,
        CombatantState actor,
        SkillDefinition? skill,
        CombatantState? target,
        Random rng,
        List<string> tickEvents)
    {
        var ctx = new ActionModifierContext();
        foreach (var (eng, st) in EnumerateClassEngines(actor))
        {
            var beforeCount = tickEvents.Count;
            eng.BeforeAction(battle, actor, skill, target, st, ctx, tickEvents, rng);
            for (var i = beforeCount; i < tickEvents.Count; i++)
                battle.AddLog(tickEvents[i]);
        }
        return ctx;
    }

    private static DamageInterceptContext InvokeClassEnginesOnDamaged(
        BattleState battle,
        CombatantState target,
        CombatantState attacker,
        int incomingDamage,
        ElementType element,
        Random rng,
        List<string> tickEvents)
    {
        var ctx = new DamageInterceptContext();
        foreach (var (eng, st) in EnumerateClassEngines(target))
        {
            var beforeCount = tickEvents.Count;
            eng.OnDamaged(battle, target, attacker, incomingDamage, element, st, ctx, tickEvents, rng);
            for (var i = beforeCount; i < tickEvents.Count; i++)
                battle.AddLog(tickEvents[i]);
        }
        return ctx;
    }

    private static void InvokeClassEnginesOnAfterDamage(
        BattleState battle,
        CombatantState attacker,
        CombatantState target,
        int damageDealt,
        bool wasCrit,
        ElementType element,
        Random rng,
        List<string> tickEvents)
    {
        foreach (var (eng, st) in EnumerateClassEngines(attacker))
        {
            var beforeCount = tickEvents.Count;
            eng.OnAfterDamage(battle, attacker, target, damageDealt, wasCrit, element, st, tickEvents, rng);
            for (var i = beforeCount; i < tickEvents.Count; i++)
                battle.AddLog(tickEvents[i]);
        }
    }

    private static void InvokeClassEnginesOnKill(
        BattleState battle,
        CombatantState attacker,
        CombatantState victim,
        Random rng,
        List<string> tickEvents)
    {
        foreach (var (eng, st) in EnumerateClassEngines(attacker))
        {
            var beforeCount = tickEvents.Count;
            eng.OnKill(battle, attacker, victim, st, tickEvents, rng);
            for (var i = beforeCount; i < tickEvents.Count; i++)
                battle.AddLog(tickEvents[i]);
        }
    }

    public static int GetEffectiveInnateMaxStacks(CombatantState c)
    {
        if (c.Innate is null) return 0;
        var bonus = c.BuildVows.Sum(v => BuildBindingVowCatalog.GetRequired(v).InnateMaxStacksBonus);
        return Math.Clamp(c.Innate.MaxStacks + bonus, 2, 10);
    }

    private static double GetBuildVowAtbBonus(CombatantState c) =>
        c.BuildVows.Sum(v => BuildBindingVowCatalog.GetRequired(v).AtbSpeedBonus);

    private static double GetBuildVowMpDiscount(CombatantState c) =>
        Math.Clamp(c.BuildVows.Sum(v => BuildBindingVowCatalog.GetRequired(v).MpCostReductionPercent), 0.0, 0.50);

    private static double GetBuildVowInnatePotencyMult(CombatantState c)
    {
        var mult = 1.0;
        foreach (var v in c.BuildVows)
            mult *= BuildBindingVowCatalog.GetRequired(v).InnatePotencyMultiplier;
        return mult;
    }

    private static double GetBuildVowDamageToShieldPercent(CombatantState c) =>
        Math.Clamp(c.BuildVows.Sum(v => BuildBindingVowCatalog.GetRequired(v).DamageToShieldPercent), 0.0, 0.35);

    private static bool IsDirectSelfHealForbidden(CombatantState actor, CombatantState target) =>
        actor.Id == target.Id && actor.BuildVows.Any(v => BuildBindingVowCatalog.GetRequired(v).ForbidDirectSelfHeal);

    public static bool EvaluateSkillCondition(
        BattleState battle,
        CombatantState actor,
        CombatantState target,
        EffectOperation op) => op.Condition switch
    {
        SkillConditionKind.None => true,
        SkillConditionKind.TargetMarked => target.MarkedRemainingTurns > 0,
        SkillConditionKind.TargetHasComboTag => !string.IsNullOrWhiteSpace(op.ComboTag)
            ? target.ActiveComboTags.ContainsKey(op.ComboTag) || actor.ActiveComboTags.ContainsKey(op.ComboTag)
            : target.ActiveComboTags.Count > 0,
        SkillConditionKind.TargetHasAnyDebuff => target.Statuses.Any(s => s.RemainingTurns > 0 && IsDebuff(s.Kind)),
        SkillConditionKind.TargetHasBurnOrPoison => target.HasStatus(StatusEffectKind.Burn) || target.HasStatus(StatusEffectKind.Poison),
        SkillConditionKind.TargetHasShield => target.ShieldHp > 0,
        SkillConditionKind.TargetBelow50Hp => target.MaxHp > 0 && (double)target.Hp / target.MaxHp <= 0.50,
        SkillConditionKind.TargetBelow30Hp => target.MaxHp > 0 && (double)target.Hp / target.MaxHp <= 0.30,
        SkillConditionKind.TargetAbove80Hp => target.MaxHp > 0 && (double)target.Hp / target.MaxHp >= 0.80,
        SkillConditionKind.TargetChannelingTelegraph => battle.ActiveTelegraph is not null && battle.ActiveTelegraph.CasterId == target.Id,
        SkillConditionKind.SelfBelow50Hp => actor.MaxHp > 0 && (double)actor.Hp / actor.MaxHp <= 0.50,
        SkillConditionKind.SelfHasShield => actor.ShieldHp > 0,
        SkillConditionKind.SelfClassResourceAtLeast => actor.ClassCharges >= Math.Max(1, op.Amount),
        SkillConditionKind.SelfInnateStacksAtLeast => actor.InnateStacks >= Math.Max(1, op.Amount),
        SkillConditionKind.SelfInClassMode => !string.IsNullOrWhiteSpace(op.ClassModeId)
            ? string.Equals(actor.ActiveClassModeId, op.ClassModeId, StringComparison.OrdinalIgnoreCase)
            : !string.IsNullOrWhiteSpace(actor.ActiveClassModeId),
        SkillConditionKind.DomainActiveAlly => battle.ActiveDomain is { RemainingTurns: > 0 } da && da.OwnerSide == actor.Side,
        SkillConditionKind.DomainActiveEnemy => battle.ActiveDomain is { RemainingTurns: > 0 } de && de.OwnerSide != actor.Side,
        SkillConditionKind.AllyCountAtLeast => battle.Combatants.Count(c => c.Side == actor.Side && c.IsAlive) >= Math.Max(2, op.Count),
        SkillConditionKind.EnemyCountAtLeast => battle.Combatants.Count(c => c.Side != actor.Side && c.IsAlive) >= Math.Max(2, op.Count),
        SkillConditionKind.LastActionWasSetup => actor.LastActionWasSetup,
        SkillConditionKind.InSubterraneanOrDungeon => actor.IsInSubterraneanZone || battle.OriginZ < 0 || !string.IsNullOrWhiteSpace(battle.InstanceId),
        _ => true
    };

    private static int ExecuteOperationV6(
        BattleState battle,
        CombatantState actor,
        CombatantState target,
        EffectOperation op,
        int accumulatedDamage,
        Random rng,
        List<string> tickEvents,
        string? skillName,
        string? skillFx)
    {
        switch (op.Op)
        {
            case EffectOp.MultiHit:
            {
                var hits = Math.Clamp(op.HitCount, 2, 4);
                var total = 0;
                for (var i = 0; i < hits && target.IsAlive; i++)
                {
                    var hitOp = new EffectOperation
                    {
                        Op = EffectOp.Damage,
                        ScalingStat = op.ScalingStat,
                        Multiplier = Math.Max(0.28, op.Multiplier),
                        DamageType = op.DamageType,
                        Element = op.Element,
                        Mutator = op.Mutator
                    };
                    total += ApplyDamageOperation(battle, actor, target, hitOp, rng, tickEvents, $"{skillName} ({i + 1}/{hits})", skillFx ?? "slash", allowCounter: i == hits - 1);
                }
                if (target.IsAlive && (op.Mutator == SkillMutatorKind.ArmorShredOnMultiHit || actor.ActiveKeystones.Contains(KeystoneRuleKind.MultiHitShredsDefense)))
                {
                    target.ArmorBrokenTurns = Math.Max(target.ArmorBrokenTurns, 2);
                    target.ArmorBreakPercent = Math.Max(target.ArmorBreakPercent, 0.22);
                    RecordLog(battle, tickEvents, $"  -> Sequência multi-golpe estilhaçou a defesa de {target.Name}!");
                }
                return total;
            }

            case EffectOp.ComboTagApply:
            {
                var tag = string.IsNullOrWhiteSpace(op.ComboTag) ? "brecha_combo" : op.ComboTag.Trim().ToLowerInvariant();
                var dur = Math.Clamp(op.DurationTurns, 1, 5);
                target.ActiveComboTags[tag] = Math.Max(target.ActiveComboTags.GetValueOrDefault(tag), dur);
                actor.LastActionWasSetup = true;
                battle.AddVisualEvent(actor.Id, target.Id, "mark", dur, false, $"SETUP: {tag.ToUpperInvariant()}", op.Element);
                RecordLog(battle, tickEvents, $"  -> [COMBO SETUP] {actor.Name} aplicou [{tag}] em {target.Name} ({dur}t).");
                return 0;
            }

            case EffectOp.ComboTagConsume:
            {
                var tag = string.IsNullOrWhiteSpace(op.ComboTag) ? "brecha_combo" : op.ComboTag.Trim().ToLowerInvariant();
                var hasOnTarget = target.ActiveComboTags.Remove(tag);
                var hasOnSelf = !hasOnTarget && actor.ActiveComboTags.Remove(tag);
                var consumed = hasOnTarget || hasOnSelf;
                var effectiveMult = consumed ? op.Multiplier * 1.65 : op.Multiplier;
                var dealt = 0;

                if (op.Multiplier > 0 && target.Side != actor.Side)
                {
                    dealt += ApplyDamageOperation(battle, actor, target, new EffectOperation
                    {
                        Op = EffectOp.Damage,
                        ScalingStat = op.ScalingStat,
                        Multiplier = effectiveMult,
                        DamageType = op.DamageType,
                        Element = op.Element,
                        Mutator = op.Mutator
                    }, rng, tickEvents, consumed ? $"FINALIZADOR: {skillName}" : skillName, consumed ? "anomaly" : skillFx);
                }

                if (consumed)
                {
                    if (op.Amount > 0)
                        actor.Mp = Math.Min(actor.MaxMp, actor.Mp + op.Amount);
                    if (op.Delta > 0)
                        actor.Atb = Math.Min(StatsCalculator.AtbMax, actor.Atb + op.Delta);

                    battle.AddVisualEvent(actor.Id, target.Id, "anomaly", dealt, true, $"COMBO CONSUMIDO: {tag.ToUpperInvariant()}!", op.Element);
                    RecordLog(battle, tickEvents, $"  -> [COMBO FECHADO!] {actor.Name} detonou [{tag}] em {target.Name}!");

                    if (op.TriggeredEffects is not null)
                    {
                        foreach (var sub in op.TriggeredEffects)
                        {
                            if (!target.IsAlive && sub.Op == EffectOp.Damage) break;
                            dealt += ExecuteOperation(battle, actor, target, sub, dealt, rng, tickEvents, skillName, skillFx);
                        }
                    }
                }
                return dealt;
            }

            case EffectOp.ConditionalBranch:
            {
                if (!EvaluateSkillCondition(battle, actor, target, op))
                    return 0;

                var dealt = 0;
                if (op.TriggeredEffects is { Count: > 0 })
                {
                    foreach (var sub in op.TriggeredEffects)
                    {
                        if (!target.IsAlive && sub.Op == EffectOp.Damage) break;
                        dealt += ExecuteOperation(battle, actor, target, sub, accumulatedDamage + dealt, rng, tickEvents, skillName, skillFx);
                    }
                }
                else if (target.Side != actor.Side)
                {
                    dealt += ApplyDamageOperation(battle, actor, target, new EffectOperation
                    {
                        Op = EffectOp.Damage,
                        ScalingStat = op.ScalingStat,
                        Multiplier = Math.Max(0.65, op.Multiplier),
                        DamageType = op.DamageType,
                        Element = op.Element
                    }, rng, tickEvents, $"Condição: {skillName}", skillFx);
                }
                return dealt;
            }

            case EffectOp.ClassResourceOp:
            {
                var gainMult = actor.BuildVows.Contains(BuildBindingVowId.DualClassFocus) ? 1.50 : 1.0;
                var amt = Math.Max(1, (int)Math.Round(Math.Max(1, op.Amount) * gainMult));
                switch (op.ClassResourceAction)
                {
                    case ClassResourceActionKind.Generate:
                        actor.ClassCharges = Math.Min(CombatantState.MaxClassCharges, actor.ClassCharges + amt);
                        battle.AddVisualEvent(actor.Id, actor.Id, "charge", actor.ClassCharges, false, $"+{amt} {actor.ResourceName}", op.Element);
                        RecordLog(battle, tickEvents, $"  -> {actor.Name} gerou +{amt} {actor.ResourceName} ({actor.ClassCharges}/{CombatantState.MaxClassCharges}).");
                        return 0;

                    case ClassResourceActionKind.SpendUpTo:
                    {
                        var spent = Math.Min(actor.ClassCharges, Math.Max(1, op.Amount));
                        actor.ClassCharges -= spent;
                        var bonus = 1.0 + (spent * 0.30);
                        return ApplyDamageOperation(battle, actor, target, new EffectOperation
                        {
                            Op = EffectOp.Damage,
                            ScalingStat = op.ScalingStat,
                            Multiplier = Math.Max(0.75, op.Multiplier) * bonus,
                            DamageType = op.DamageType,
                            Element = op.Element
                        }, rng, tickEvents, skillName, skillFx);
                    }

                    case ClassResourceActionKind.Overcharge:
                        actor.ClassCharges = CombatantState.MaxClassCharges;
                        actor.Atb = Math.Min(StatsCalculator.AtbMax, actor.Atb + 160);
                        RecordLog(battle, tickEvents, $"  -> [SOBRECARGA!] {actor.Name} preencheu {actor.ResourceName} ao máximo!");
                        return 0;

                    case ClassResourceActionKind.TransferToAlly:
                    {
                        var ally = battle.Combatants.FirstOrDefault(c => c.Side == actor.Side && c.Id != actor.Id && c.IsAlive) ?? actor;
                        ally.ClassCharges = Math.Min(CombatantState.MaxClassCharges, ally.ClassCharges + amt);
                        ally.Atb = Math.Min(StatsCalculator.AtbMax, ally.Atb + 140);
                        RecordLog(battle, tickEvents, $"  -> {actor.Name} transferiu energia para {ally.Name} (+{amt} recurso, +140 BTA)!");
                        return 0;
                    }

                    case ClassResourceActionKind.ConvertToShield:
                    {
                        var spent = Math.Max(1, actor.ClassCharges);
                        actor.ClassCharges = 0;
                        var sh = Math.Max(18, (int)Math.Round(actor.MaxHp * (0.10 + spent * 0.06)));
                        actor.ShieldHp += sh;
                        battle.AddVisualEvent(actor.Id, actor.Id, "shield", sh, false, $"ESCUDO +{sh}", op.Element);
                        RecordLog(battle, tickEvents, $"  -> {actor.Name} converteu {spent} {actor.ResourceName} em Escudo (+{sh})!");
                        return 0;
                    }
                    default:
                        return 0;
                }
            }

            case EffectOp.ClassModeShift:
            {
                var mode = string.IsNullOrWhiteSpace(op.ClassModeId) ? "postura_avancada" : op.ClassModeId.Trim();
                var dur = Math.Clamp(op.DurationTurns, 2, 5);
                actor.ActiveClassModeId = mode;
                actor.ActiveClassModeTurns = dur;
                actor.LastActionWasSetup = true;
                if (actor.ActiveKeystones.Contains(KeystoneRuleKind.SetupSkillsZeroMpOnModeShift))
                    actor.NextSetupZeroMp = true;
                battle.AddVisualEvent(actor.Id, actor.Id, "transform", dur, false, $"MODO: {mode.ToUpperInvariant()}", op.Element);
                RecordLog(battle, tickEvents, $"  -> {actor.Name} alternou para o modo [{mode}] ({dur}t)!");
                return 0;
            }

            case EffectOp.ResourceConvert:
            {
                switch (op.ConvertKind)
                {
                    case ResourceConvertKind.HpToMp:
                    {
                        var cost = Math.Max(5, (int)Math.Round(actor.MaxHp * Math.Clamp(op.Percent > 0 ? op.Percent : 0.12, 0.05, 0.30)));
                        actor.Hp = Math.Max(1, actor.Hp - cost);
                        var mpGain = Math.Max(12, cost / 2);
                        actor.Mp = Math.Min(actor.MaxMp, actor.Mp + mpGain);
                        RecordLog(battle, tickEvents, $"  -> {actor.Name} converteu {cost} HP em +{mpGain} MP!");
                        return 0;
                    }
                    case ResourceConvertKind.MpToShield:
                    {
                        var spend = Math.Min(actor.Mp, Math.Max(8, op.Amount > 0 ? op.Amount : 15));
                        actor.Mp -= spend;
                        var sh = Math.Max(20, spend * 4);
                        actor.ShieldHp += sh;
                        RecordLog(battle, tickEvents, $"  -> {actor.Name} converteu {spend} MP em +{sh} Escudo!");
                        return 0;
                    }
                    case ResourceConvertKind.ShieldToDamage:
                    {
                        var consumedShield = actor.ShieldHp;
                        actor.ShieldHp = 0;
                        var mult = Math.Max(0.85, op.Multiplier) + Math.Min(1.5, consumedShield / Math.Max(40.0, actor.MaxHp * 0.25));
                        return ApplyDamageOperation(battle, actor, target, new EffectOperation
                        {
                            Op = EffectOp.Damage,
                            ScalingStat = op.ScalingStat,
                            Multiplier = mult,
                            DamageType = op.DamageType,
                            Element = op.Element
                        }, rng, tickEvents, skillName, "anomaly");
                    }
                    case ResourceConvertKind.ClassResourceToAtb:
                    {
                        var spent = Math.Max(1, actor.ClassCharges);
                        actor.ClassCharges = 0;
                        var boost = Math.Min(600, spent * 130);
                        actor.Atb = Math.Min(StatsCalculator.AtbMax, actor.Atb + boost);
                        RecordLog(battle, tickEvents, $"  -> {actor.Name} converteu {spent} {actor.ResourceName} em +{boost} BTA!");
                        return 0;
                    }
                    case ResourceConvertKind.DebuffsToCharges:
                    {
                        var removed = actor.Statuses.RemoveAll(s => IsDebuff(s.Kind));
                        var gained = Math.Max(1, removed);
                        actor.ClassCharges = Math.Min(CombatantState.MaxClassCharges, actor.ClassCharges + gained);
                        RecordLog(battle, tickEvents, $"  -> {actor.Name} purificou {removed} debuff(s) convertendo em +{gained} {actor.ResourceName}!");
                        return 0;
                    }
                    default:
                        return 0;
                }
            }

            case EffectOp.DelayTrigger:
            {
                var turns = Math.Clamp(op.DelayTurns, 1, 3);
                var delayed = op.TriggeredEffects is { Count: > 0 }
                    ? op.TriggeredEffects.ToList()
                    : [new EffectOperation { Op = EffectOp.Damage, ScalingStat = op.ScalingStat, Multiplier = Math.Max(1.15, op.Multiplier), DamageType = op.DamageType, Element = op.Element }];

                target.PendingDelayedTriggers.Add(new PendingDelayedTrigger
                {
                    SourceActorId = actor.Id,
                    SkillName = skillName ?? "Eco Retardado",
                    RemainingTurns = turns,
                    Effects = delayed,
                    Element = op.Element
                });
                battle.AddVisualEvent(actor.Id, target.Id, "chrono", turns, false, $"ECO EM {turns}T", op.Element);
                RecordLog(battle, tickEvents, $"  -> [TEMPORIZADOR] {actor.Name} plantou efeito retardado em {target.Name} (detona em {turns}t)!");
                return 0;
            }

            case EffectOp.AllyLinkBuff:
            {
                var ally = target.Side == actor.Side && target.Id != actor.Id
                    ? target
                    : battle.Combatants.FirstOrDefault(c => c.Side == actor.Side && c.Id != actor.Id && c.IsAlive) ?? actor;
                var dur = Math.Clamp(op.DurationTurns, 2, 5);
                actor.LinkedAllyId = ally.Id;
                actor.LinkedAllyTurns = dur;
                var sh = Math.Max(16, (int)Math.Round(actor.MaxHp * 0.14));
                ally.ShieldHp += sh;
                battle.AddVisualEvent(actor.Id, ally.Id, "heal", sh, false, $"VÍNCULO +{sh}", ElementType.Holy);
                RecordLog(battle, tickEvents, $"  -> {actor.Name} vinculou-se a {ally.Name} por {dur}t (+{sh} Escudo e proteção compartilhada)!");
                return 0;
            }

            case EffectOp.TargetDisplace:
            {
                var shift = Math.Clamp(op.Delta != 0 ? Math.Abs(op.Delta) : 220, 80, 450);
                target.Atb = Math.Max(0, target.Atb - shift);
                target.Threat = Math.Max(0, target.Threat - 40);
                if (battle.ActiveTelegraph is not null && battle.ActiveTelegraph.CasterId == target.Id && battle.ActiveTelegraph.Interruptible)
                {
                    battle.ActiveTelegraph = null;
                    RecordLog(battle, tickEvents, $"  -> [DESLOCAMENTO!] {actor.Name} quebrou a conjuração de {target.Name}!");
                }
                battle.AddVisualEvent(actor.Id, target.Id, "chrono", shift, false, $"ATRASO -{shift}", op.Element);
                return 0;
            }

            case EffectOp.StealBuff:
            {
                var count = Math.Clamp(op.Count, 1, 2);
                var buffs = target.Statuses.Where(s => s.RemainingTurns > 0 && !IsDebuff(s.Kind)).Take(count).ToList();
                foreach (var buff in buffs)
                {
                    target.Statuses.Remove(buff);
                    ApplyOrRefreshStatus(actor, new ActiveStatusEffect
                    {
                        Kind = buff.Kind,
                        RemainingTurns = Math.Max(2, buff.RemainingTurns),
                        Potency = buff.Potency,
                        ModStat = buff.ModStat,
                        StatPercent = buff.StatPercent
                    });
                }
                if (buffs.Count > 0)
                {
                    battle.AddVisualEvent(actor.Id, target.Id, "devour", buffs.Count, true, $"ROUBOU {buffs.Count} BUFF!", ElementType.Arcane);
                    RecordLog(battle, tickEvents, $"  -> {actor.Name} roubou {buffs.Count} efeito(s) positivo(s) de {target.Name}!");
                }
                return 0;
            }

            case EffectOp.OverworldSkillMod:
            {
                // Modificador de gameplay de mundo: fora de combate altera WorldSimulation; se acionado em combate, concede foco tático leve.
                actor.Atb = Math.Min(StatsCalculator.AtbMax, actor.Atb + 65);
                return 0;
            }

            case EffectOp.PhenomenonSeed:
            {
                return ApplyPhenomenonMarkAndCheckResonance(battle, actor, target, op.Phenomenon, Math.Clamp(op.DurationTurns, 2, 5), rng, tickEvents);
            }

            case EffectOp.InnatePulse:
            {
                if (actor.Innate is null)
                    return 0;

                var gain = Math.Max(1, op.Amount);
                return AdvanceInnateStacks(battle, actor, target, gain, rng, tickEvents);
            }

            case EffectOp.KeystoneRuleMod:
            {
                if (op.KeystoneRule != KeystoneRuleKind.None)
                {
                    actor.ActiveKeystones.Add(op.KeystoneRule);
                    RecordLog(battle, tickEvents, $"  -> [PEDRA ANGULAR] {actor.Name} ativou regra [{op.KeystoneRule}]!");
                }
                return 0;
            }

            default:
                return 0;
        }
    }

    public static int ApplyPhenomenonMarkAndCheckResonance(
        BattleState battle,
        CombatantState actor,
        CombatantState target,
        PhenomenonTag incomingTag,
        int durationTurns,
        Random rng,
        List<string> tickEvents)
    {
        if (battle.IsPvp && actor.Innate is not null)
            battle.RevealPvpFact(actor.Id, "phenomenon");

        var dealt = 0;

        // Verifica se outro jogador do mesmo lado já plantou um Fenômeno no alvo -> RESSONÂNCIA COOPERATIVA (Double Tech)!
        var existingOtherPlayerMark = target.PhenomenonMarks.Values
            .FirstOrDefault(m => m.RemainingTurns > 0 && m.OwnerSide == actor.Side && m.OwnerId != actor.Id);

        if (existingOtherPlayerMark is not null)
        {
            target.PhenomenonMarks.Remove(existingOtherPlayerMark.Tag);
            var reaction = CooperativeResonanceEngine.Lookup(existingOtherPlayerMark.Tag, incomingTag);
            var partner = battle.Combatants.FirstOrDefault(c => c.Id == existingOtherPlayerMark.OwnerId);
            var vowResonanceBonus = 1.0 + actor.BuildVows.Sum(v => BuildBindingVowCatalog.GetRequired(v).PhenomenonResonanceBonus);
            if (actor.ActiveKeystones.Contains(KeystoneRuleKind.PhenomenonDoubleResonance))
                vowResonanceBonus *= 1.35;

            battle.AddVisualEvent(actor.Id, target.Id, reaction.BannerFx, 0, true, $"RESSONÂNCIA: {reaction.Name.ToUpperInvariant()}!", reaction.Element);
            RecordLog(battle, tickEvents, $"[RESSONÂNCIA COOPERATIVA!] {actor.Name} ({incomingTag}) + {partner?.Name ?? "Aliado"} ({existingOtherPlayerMark.Tag}) => [{reaction.Name}]! {reaction.Description}");

            if (target.IsAlive && target.Side != actor.Side && reaction.BonusDamageMultiplier > 0)
            {
                dealt += ApplyDamageOperation(battle, actor, target, new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = actor.Stats.Mag > actor.Stats.Str ? StatKind.Mag : StatKind.Str,
                    Multiplier = reaction.BonusDamageMultiplier * vowResonanceBonus,
                    DamageType = reaction.Element == ElementType.Physical ? DamageType.Physical : DamageType.Magical,
                    Element = reaction.Element
                }, rng, tickEvents, reaction.Name, reaction.BannerFx, allowCounter: false);
            }

            if (target.IsAlive && reaction.EnemyAtbPenalty > 0)
                target.Atb = Math.Max(0, target.Atb - reaction.EnemyAtbPenalty);

            if (target.IsAlive && reaction.BreakEnemyArmor)
            {
                target.ArmorBrokenTurns = Math.Max(target.ArmorBrokenTurns, 3);
                target.ArmorBreakPercent = Math.Max(target.ArmorBreakPercent, 0.30);
            }

            if (target.IsAlive && reaction.InflictStatus.HasValue && reaction.InflictStatus.Value != StatusEffectKind.Haste)
            {
                ApplyOrRefreshStatus(target, new ActiveStatusEffect
                {
                    Kind = reaction.InflictStatus.Value,
                    RemainingTurns = reaction.InflictStatus.Value == StatusEffectKind.Stun ? 1 : 2,
                    Potency = 0.16
                });
            }

            foreach (var ally in battle.Combatants.Where(c => c.Side == actor.Side && c.IsAlive))
            {
                if (reaction.PartyHealPercent > 0 && !IsDirectSelfHealForbidden(actor, ally))
                {
                    var heal = Math.Max(8, (int)Math.Round(ally.MaxHp * (reaction.PartyHealPercent / 100.0)));
                    ally.Hp = Math.Min(ally.MaxHp, ally.Hp + heal);
                }
                if (reaction.PartyShieldPercent > 0)
                {
                    var sh = Math.Max(10, (int)Math.Round(ally.MaxHp * (reaction.PartyShieldPercent / 100.0)));
                    ally.ShieldHp += sh;
                }
                if (reaction.AllyAtbBonus > 0)
                    ally.Atb = Math.Min(StatsCalculator.AtbMax, ally.Atb + reaction.AllyAtbBonus);
                if (reaction.InflictStatus == StatusEffectKind.Haste)
                    ApplyOrRefreshStatus(ally, new ActiveStatusEffect { Kind = StatusEffectKind.Haste, RemainingTurns = 2, Potency = 0.50 });
            }

            return dealt;
        }

        // Planta a marca de Fenômeno no alvo
        target.PhenomenonMarks[incomingTag] = new PhenomenonMarkState
        {
            Tag = incomingTag,
            OwnerId = actor.Id,
            OwnerSide = actor.Side,
            RemainingTurns = durationTurns
        };
        RecordLog(battle, tickEvents, $"  -> [FENÔMENO] {actor.Name} marcou {target.Name} com [{incomingTag}] ({durationTurns}t).");
        return 0;
    }

    private static void TryTriggerInnateOnEvent(
        BattleState battle,
        CombatantState owner,
        CombatantState other,
        PassiveTriggerEvent ev,
        Random rng,
        List<string> tickEvents)
    {
        if (!owner.IsAlive || owner.Innate is null || battle.PassiveTriggerDepth >= 2)
            return;
        if (owner.Innate.TriggerEvent != ev)
            return;

        var condOp = new EffectOperation { Condition = owner.Innate.TriggerCondition };
        if (!EvaluateSkillCondition(battle, owner, other, condOp))
            return;

        battle.PassiveTriggerDepth++;
        try
        {
            var stackGain = owner.InnateAwakenedFormActive ? 2 : 1;
            AdvanceInnateStacks(battle, owner, other, stackGain, rng, tickEvents);
        }
        finally
        {
            battle.PassiveTriggerDepth = Math.Max(0, battle.PassiveTriggerDepth - 1);
        }
    }

    public static int AdvanceInnateStacks(
        BattleState battle,
        CombatantState owner,
        CombatantState other,
        int gain,
        Random rng,
        List<string> tickEvents)
    {
        if (owner.Innate is null || !owner.IsAlive)
            return 0;

        var innate = owner.Innate;
        var maxStacks = GetEffectiveInnateMaxStacks(owner);
        var threshold = owner.ActiveKeystones.Contains(KeystoneRuleKind.InnateTriggersAtHalfThreshold)
            ? Math.Max(2, innate.OverloadThreshold / 2)
            : innate.OverloadThreshold;

        owner.InnateStacks = Math.Min(maxStacks, owner.InnateStacks + Math.Max(1, gain));
        if (battle.IsPvp)
            battle.RevealPvpFact(owner.Id, "resource");

        var dealt = 0;
        if (owner.InnateStacks < threshold)
            return 0;

        // Dispara Payoff da Individualidade!
        owner.InnateStacks = Math.Max(0, owner.InnateStacks - threshold);
        if (battle.IsPvp)
        {
            battle.RevealPvpFact(owner.Id, "name");
            battle.RevealPvpFact(owner.Id, "payoff");
            battle.RevealPvpFact(owner.Id, "phenomenon");
        }

        var potencyMult = GetBuildVowInnatePotencyMult(owner);
        var target = other.Side != owner.Side && other.IsAlive
            ? other
            : battle.Combatants.FirstOrDefault(c => c.Side != owner.Side && c.IsAlive) ?? owner;

        battle.AddVisualEvent(owner.Id, target.Id, "innate_payoff", owner.Innate.AwakeningStage, true, $"INDIVIDUALIDADE: {innate.Name.ToUpperInvariant()}!", innate.CoreSkill.Element);
        RecordLog(battle, tickEvents, $"[INDIVIDUALIDADE!] {owner.Name} desencadeou [{innate.Name}]!");

        foreach (var payOp in innate.PayoffEffects)
        {
            var scaled = potencyMult > 1.01
                ? new EffectOperation
                {
                    Op = payOp.Op,
                    ScalingStat = payOp.ScalingStat,
                    Multiplier = Math.Round(payOp.Multiplier * potencyMult, 2),
                    DamageType = payOp.DamageType,
                    Element = payOp.Element,
                    Amount = (int)Math.Round(payOp.Amount * potencyMult),
                    Percent = Math.Min(0.85, Math.Round(payOp.Percent * potencyMult, 2)),
                    Flat = payOp.Flat,
                    Status = payOp.Status,
                    Chance = payOp.Chance,
                    DurationTurns = payOp.DurationTurns,
                    Potency = payOp.Potency,
                    DispelKind = payOp.DispelKind,
                    Count = payOp.Count,
                    Delta = (int)Math.Round(payOp.Delta * potencyMult),
                    SealName = payOp.SealName,
                    HitCount = payOp.HitCount,
                    Phenomenon = payOp.Phenomenon
                }
                : payOp;

            var payTarget = scaled.Op is EffectOp.Heal or EffectOp.Shield or EffectOp.RestoreMp or EffectOp.ReflectShield or EffectOp.EchoLoop or EffectOp.Overdrive or EffectOp.Transform or EffectOp.DomainExpand
                ? owner
                : target;
            dealt += ExecuteOperation(battle, owner, payTarget, scaled, dealt, rng, tickEvents, innate.Name, "domain");
        }

        // Planta a Tag de Fenômeno primária da Individualidade no alvo (podendo disparar Ressonância Cooperativa!)
        if (innate.PhenomenonTags.Count > 0 && target.IsAlive && target.Side != owner.Side)
        {
            dealt += ApplyPhenomenonMarkAndCheckResonance(battle, owner, target, innate.PhenomenonTags[0], 3, rng, tickEvents);
        }

        // Marco Nv. 30 — Técnica Derivada
        if (innate.AwakeningStage >= 30 && innate.DerivedTechnique is not null)
        {
            foreach (var bonusOp in innate.DerivedTechnique.BonusEffects)
            {
                var bTarget = bonusOp.Op is EffectOp.AtbShift && bonusOp.Delta > 0 ? owner : target;
                dealt += ExecuteOperation(battle, owner, bTarget, bonusOp, dealt, rng, tickEvents, innate.DerivedTechnique.Name, "domain");
            }
        }

        // Marco Nv. 60 — Forma Desperta (ativa sobrecarga de 3 turnos)
        if (innate.AwakeningStage >= 60 && innate.AwakenedForm is not null && !owner.InnateAwakenedFormActive)
        {
            owner.InnateAwakenedFormActive = true;
            owner.InnateAwakenedFormTurns = 3;
            owner.ActiveFormName = innate.AwakenedForm.Name;
            owner.TransformRemainingTurns = Math.Max(owner.TransformRemainingTurns, 3);
            owner.TransformDamageBonus = Math.Max(owner.TransformDamageBonus, 0.35);
            battle.AddVisualEvent(owner.Id, owner.Id, "awakened_form", 60, true, $"FORMA DESPERTA: {innate.Title.ToUpperInvariant()}!", innate.CoreSkill.Element);
            RecordLog(battle, tickEvents, $"[DESPERTAR Nv.60!] {owner.Name} entrou em [{innate.AwakenedForm.Name}]!");
        }

        // Marco Nv. 90 — Expansão de Domínio Pessoal (1x por batalha ao completar sobrecarga)
        if (innate.AwakeningStage >= 90 && innate.PersonalDomain is not null && !owner.InnateDomainUsedInBattle)
        {
            owner.InnateDomainUsedInBattle = true;
            battle.ActiveDomain = new ActiveArenaDomain
            {
                Name = innate.PersonalDomain.Name,
                OwnerId = owner.Id,
                OwnerSide = owner.Side,
                Element = innate.CoreSkill.Element,
                Potency = 0.35,
                RemainingTurns = 4,
                Rule = innate.PersonalDomain.PersonalDomainRule,
                ArenaTheme = innate.PersonalDomain.PersonalDomainTheme
            };
            battle.AddVisualEvent(owner.Id, owner.Id, "personal_domain", 90, true, $"DOMÍNIO PESSOAL: {innate.Name.ToUpperInvariant()}!", innate.CoreSkill.Element);
            RecordLog(battle, tickEvents, $"[DOMÍNIO PESSOAL Nv.90!] {owner.Name} expandiu [{innate.PersonalDomain.Name}]!");
        }

        return dealt;
    }

    private static void DecrementV6TurnState(CombatantState combatant, BattleState? battle, Random? rng, List<string>? tickEvents)
    {
        combatant.TurnsTaken++;

        // Combo tags
        foreach (var key in combatant.ActiveComboTags.Keys.ToList())
        {
            combatant.ActiveComboTags[key]--;
            if (combatant.ActiveComboTags[key] <= 0)
                combatant.ActiveComboTags.Remove(key);
        }

        // Phenomenon marks
        foreach (var tag in combatant.PhenomenonMarks.Keys.ToList())
        {
            combatant.PhenomenonMarks[tag].RemainingTurns--;
            if (combatant.PhenomenonMarks[tag].RemainingTurns <= 0)
                combatant.PhenomenonMarks.Remove(tag);
        }

        // Forma Desperta Nv. 60
        if (combatant.InnateAwakenedFormTurns > 0)
        {
            combatant.InnateAwakenedFormTurns--;
            if (combatant.InnateAwakenedFormTurns <= 0)
                combatant.InnateAwakenedFormActive = false;
        }

        // Modo de classe temporário
        if (combatant.ActiveClassModeTurns > 0)
        {
            combatant.ActiveClassModeTurns--;
            if (combatant.ActiveClassModeTurns <= 0)
                combatant.ActiveClassModeId = null;
        }

        // Vínculo com aliado
        if (combatant.LinkedAllyTurns > 0)
        {
            combatant.LinkedAllyTurns--;
            if (combatant.LinkedAllyTurns <= 0)
                combatant.LinkedAllyId = null;
        }

        // Efeitos retardados (DelayTrigger)
        if (battle is not null && tickEvents is not null && combatant.PendingDelayedTriggers.Count > 0)
        {
            var effectiveRng = rng ?? new Random((int)(battle.Tick + 17));
            for (var i = combatant.PendingDelayedTriggers.Count - 1; i >= 0; i--)
            {
                var pending = combatant.PendingDelayedTriggers[i];
                pending.RemainingTurns--;
                if (pending.RemainingTurns <= 0)
                {
                    combatant.PendingDelayedTriggers.RemoveAt(i);
                    if (combatant.IsAlive)
                    {
                        var source = battle.Combatants.FirstOrDefault(c => c.Id == pending.SourceActorId) ?? combatant;
                        RecordLog(battle, tickEvents, $"[ECO RETARDADO!] [{pending.SkillName}] detonou em {combatant.Name}!");
                        foreach (var sub in pending.Effects)
                        {
                            if (!combatant.IsAlive && sub.Op == EffectOp.Damage) break;
                            ExecuteOperation(battle, source, combatant, sub, 0, effectiveRng, tickEvents, pending.SkillName, "chrono");
                        }
                    }
                }
            }
        }
    }
}
