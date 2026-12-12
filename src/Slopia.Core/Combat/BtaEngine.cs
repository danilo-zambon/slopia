using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Combat;

/// <summary>
/// Motor determinístico de Combate BTA (Batalha em Tempo Ativo) multiplayer + Executor da Effect DSL v1.
/// Executado exclusivamente pelo servidor a cada tick (20 Hz).
/// </summary>
public static class BtaEngine
{
    public const int AntiAfkTicks = 300; // 15s a 20 Hz

    public static bool QueueAction(
        BattleState battle,
        string combatantId,
        BattleActionType action,
        string? targetId,
        string? skillId = null)
    {
        if (battle.Outcome != BattleOutcome.Ongoing)
            return false;

        var actor = battle.Combatants.FirstOrDefault(c => c.Id == combatantId && c.IsAlive);
        if (actor is null)
            return false;

        if (action == BattleActionType.UseSkill)
        {
            var skill = actor.Skills.FirstOrDefault(s => s.Kind == SkillKind.Active && s.Id.Equals(skillId, StringComparison.OrdinalIgnoreCase));
            if (skill is null)
                return false;
        }

        actor.QueuedAction = action;
        actor.QueuedTargetId = targetId;
        actor.QueuedSkillId = skillId;
        actor.AfkTicksAtFullAtb = 0;
        return true;
    }

    public static bool JoinAsAlly(BattleState battle, CombatantState ally)
    {
        if (battle.Outcome != BattleOutcome.Ongoing)
            return false;

        if (battle.Combatants.Any(c => c.Id == ally.Id))
            return false;

        ally.Atb = Math.Clamp(100 + (ally.Stats.Dex * 10), 100, 300);
        ally.IsDefending = false;
        ally.AfkTicksAtFullAtb = 0;
        ally.QueuedAction = BattleActionType.None;
        ally.QueuedSkillId = null;
        battle.Combatants.Add(ally);
        battle.AddLog($">>> {ally.Name} entrou na batalha para ajudar!");
        return true;
    }

    public static List<string> AdvanceTick(BattleState battle, Random rng)
    {
        var tickEvents = new List<string>();
        if (battle.Outcome != BattleOutcome.Ongoing)
            return tickEvents;

        battle.Tick++;

        foreach (var combatant in battle.Combatants)
        {
            if (!combatant.IsAlive)
                continue;

            var speedMult = GetAtbSpeedMultiplier(combatant);
            if (combatant.Atb < StatsCalculator.AtbMax)
            {
                if (speedMult > 0)
                {
                    combatant.Atb = Math.Min(StatsCalculator.AtbMax, combatant.Atb + (combatant.Derived.AtbRatePerTick * speedMult));
                }
                else if (battle.Tick % 40 == 0)
                {
                    // Stop expira gradualmente a cada ~2s (40 ticks)
                    TickDownStatus(combatant, StatusEffectKind.Stop, battle, tickEvents);
                }
            }
            else if (combatant.IsPlayer && combatant.QueuedAction == BattleActionType.None)
            {
                combatant.AfkTicksAtFullAtb++;
                if (combatant.AfkTicksAtFullAtb >= AntiAfkTicks)
                {
                    combatant.QueuedAction = BattleActionType.Defend;
                }
            }
        }

        var readyActors = battle.Combatants
            .Where(c => c.IsAlive && c.Atb >= StatsCalculator.AtbMax)
            .OrderByDescending(c => c.Stats.Dex)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .ToList();

        foreach (var actor in readyActors)
        {
            if (battle.Outcome != BattleOutcome.Ongoing || !actor.IsAlive)
                break;

            if (!actor.IsPlayer)
            {
                ExecuteTurnWithLifecycle(battle, actor, rng, tickEvents, isMonster: true);
            }
            else if (actor.QueuedAction != BattleActionType.None)
            {
                ExecuteTurnWithLifecycle(battle, actor, rng, tickEvents, isMonster: false);
            }

            UpdateOutcome(battle, tickEvents);
        }

        return tickEvents;
    }

    private static void ExecuteTurnWithLifecycle(
        BattleState battle,
        CombatantState actor,
        Random rng,
        List<string> tickEvents,
        bool isMonster)
    {
        // 1. Efeitos periódicos no início do turno (Regen, Poison, Burn) + passivas OnTurnStart
        ProcessTurnStartEffects(battle, actor, rng, tickEvents);
        if (!actor.IsAlive)
            return;

        // 2. Stun consome o turno
        if (actor.HasStatus(StatusEffectKind.Stun))
        {
            RecordLog(battle, tickEvents, $"{actor.Name} está atordoado e perdeu o turno!");
            actor.Atb = 0;
            actor.QueuedAction = BattleActionType.None;
            actor.QueuedSkillId = null;
            DecrementTurnStatuses(actor);
            return;
        }

        if (isMonster)
        {
            ExecuteMonsterTurn(battle, actor, rng, tickEvents);
        }
        else
        {
            ExecutePlayerTurn(battle, actor, rng, tickEvents);
        }

        DecrementTurnStatuses(actor);
    }

    private static void ExecutePlayerTurn(BattleState battle, CombatantState actor, Random rng, List<string> tickEvents)
    {
        var action = actor.QueuedAction;
        var targetId = actor.QueuedTargetId;
        var skillId = actor.QueuedSkillId;

        actor.QueuedAction = BattleActionType.None;
        actor.QueuedTargetId = null;
        actor.QueuedSkillId = null;
        actor.AfkTicksAtFullAtb = 0;

        switch (action)
        {
            case BattleActionType.Attack:
                actor.IsDefending = false;
                var target = ResolveSingleTarget(battle, OppositeSide(actor.Side), targetId);
                if (target is not null)
                {
                    ApplyDamageOperation(battle, actor, target, new EffectOperation
                    {
                        Op = EffectOp.Damage,
                        ScalingStat = StatKind.Str,
                        Multiplier = 1.0,
                        DamageType = DamageType.Physical,
                        Element = ElementType.Physical
                    }, rng, tickEvents, skillName: null);
                }
                actor.Atb = 0;
                break;

            case BattleActionType.Defend:
                actor.IsDefending = true;
                actor.Atb = 0;
                RecordLog(battle, tickEvents, $"{actor.Name} assumiu postura defensiva (-45% dano).");
                break;

            case BattleActionType.Flee:
                actor.IsDefending = false;
                actor.Atb = 0;
                if (battle.PvpMode == PvpMode.ConsensualDuel)
                {
                    // Em duelo consensual, fugir equivale a desistir (vitória do adversário sem perda de itens)
                    battle.Outcome = actor.Side == CombatantSide.Allies
                        ? BattleOutcome.EnemiesWon
                        : BattleOutcome.AlliesWon;
                    RecordLog(battle, tickEvents, $"{actor.Name} desistiu do duelo!");
                }
                else
                {
                    var fleeChance = Math.Clamp(0.55 + (actor.Stats.Dex * 0.01), 0.55, 0.90);
                    if (rng.NextDouble() <= fleeChance)
                    {
                        battle.Outcome = BattleOutcome.Fled;
                        RecordLog(battle, tickEvents, $"{actor.Name} abriu rota de fuga! Combate encerrado.");
                    }
                    else
                    {
                        RecordLog(battle, tickEvents, $"{actor.Name} tentou fugir, mas o inimigo bloqueou a saída!");
                    }
                }
                break;

            case BattleActionType.UseSkill:
                actor.IsDefending = false;
                ExecuteSkill(battle, actor, skillId, targetId, rng, tickEvents);
                actor.Atb = 0;
                break;
        }
    }

    private static void ExecuteMonsterTurn(BattleState battle, CombatantState monster, Random rng, List<string> tickEvents)
    {
        monster.IsDefending = false;
        var enemySide = OppositeSide(monster.Side);
        var livingTargets = battle.Combatants.Where(c => c.Side == enemySide && c.IsAlive).ToList();
        if (livingTargets.Count == 0)
            return;

        // Escolha de alvo ponderada por Threat (prepara terreno para tanques, NPCs aliados e Raids!)
        var target = PickTargetByThreat(livingTargets, rng);

        // 40% de chance de usar uma skill DSL do monstro se tiver MP
        var usableSkills = monster.Skills
            .Where(s => s.Kind == SkillKind.Active && monster.Mp >= s.MpCost)
            .ToList();

        if (usableSkills.Count > 0 && !monster.HasStatus(StatusEffectKind.Silence) && rng.NextDouble() < 0.40)
        {
            var chosen = usableSkills[rng.Next(usableSkills.Count)];
            ExecuteSkill(battle, monster, chosen.Id, target.Id, rng, tickEvents);
        }
        else
        {
            ApplyDamageOperation(battle, monster, target, new EffectOperation
            {
                Op = EffectOp.Damage,
                ScalingStat = StatKind.Str,
                Multiplier = 1.0,
                DamageType = DamageType.Physical,
                Element = ElementType.Physical
            }, rng, tickEvents, skillName: null);
        }

        monster.Atb = 0;
    }

    private static void ExecuteSkill(
        BattleState battle,
        CombatantState actor,
        string? skillId,
        string? preferredTargetId,
        Random rng,
        List<string> tickEvents)
    {
        var skill = actor.Skills.FirstOrDefault(s => s.Kind == SkillKind.Active && s.Id.Equals(skillId, StringComparison.OrdinalIgnoreCase));
        if (skill is null)
        {
            RecordLog(battle, tickEvents, $"{actor.Name} tentou usar uma habilidade desconhecida.");
            return;
        }

        var isMagicalSkill = skill.Effects.Any(e => e.Op == EffectOp.Damage && e.DamageType == DamageType.Magical)
                             || skill.Element is ElementType.Fire or ElementType.Ice or ElementType.Lightning or ElementType.Arcane or ElementType.Holy or ElementType.Shadow;

        if (isMagicalSkill && actor.HasStatus(StatusEffectKind.Silence))
        {
            RecordLog(battle, tickEvents, $"{actor.Name} está Silenciado e não pôde conjurar {skill.Name}!");
            return;
        }

        if (actor.Mp < skill.MpCost)
        {
            RecordLog(battle, tickEvents, $"{actor.Name} não tem MP suficiente para {skill.Name} (precisa de {skill.MpCost} MP).");
            return;
        }

        actor.Mp -= skill.MpCost;
        var targets = ResolveSkillTargets(battle, actor, skill.Target, preferredTargetId);
        if (targets.Count == 0)
            return;

        RecordLog(battle, tickEvents, $"{actor.Name} usou [{skill.Name}]!");

        var totalDamageDealt = 0;
        foreach (var target in targets)
        {
            if (!target.IsAlive)
                continue;

            foreach (var op in skill.Effects)
            {
                if (!target.IsAlive && op.Op is not (EffectOp.Lifesteal or EffectOp.ThreatMod or EffectOp.RestoreMp))
                    continue;

                totalDamageDealt += ExecuteOperation(battle, actor, target, op, totalDamageDealt, rng, tickEvents, skill.Name);
            }
        }
    }

    private static int ExecuteOperation(
        BattleState battle,
        CombatantState actor,
        CombatantState target,
        EffectOperation op,
        int accumulatedDamage,
        Random rng,
        List<string> tickEvents,
        string? skillName)
    {
        switch (op.Op)
        {
            case EffectOp.Damage:
                return ApplyDamageOperation(battle, actor, target, op, rng, tickEvents, skillName);

            case EffectOp.Heal:
            {
                var statVal = GetEffectiveStat(actor, op.ScalingStat);
                var amount = Math.Max(4, (int)Math.Round((statVal * 2.2 + actor.Level * 3) * op.Multiplier));
                var before = target.Hp;
                target.Hp = Math.Min(target.MaxHp, target.Hp + amount);
                var actual = target.Hp - before;
                actor.Threat += actual * 0.5;
                RecordLog(battle, tickEvents, $"  -> {target.Name} recuperou +{actual} HP.");
                return 0;
            }

            case EffectOp.RestoreMp:
            {
                var gain = op.Amount > 0 ? op.Amount : (int)Math.Round(target.MaxMp * op.Percent);
                var before = target.Mp;
                target.Mp = Math.Min(target.MaxMp, target.Mp + Math.Max(1, gain));
                RecordLog(battle, tickEvents, $"  -> {target.Name} recuperou +{target.Mp - before} MP.");
                return 0;
            }

            case EffectOp.ApplyStatus:
            {
                if (rng.NextDouble() <= op.Chance)
                {
                    ApplyOrRefreshStatus(target, new ActiveStatusEffect
                    {
                        Kind = op.Status,
                        RemainingTurns = Math.Max(1, op.DurationTurns),
                        Potency = op.Potency
                    });
                    RecordLog(battle, tickEvents, $"  -> {target.Name} recebeu [{FormatStatusPtBr(op.Status)}] ({op.DurationTurns}t).");
                }
                return 0;
            }

            case EffectOp.Dispel:
            {
                var wantDebuff = !op.DispelKind.Equals("buff", StringComparison.OrdinalIgnoreCase);
                var removed = 0;
                for (var i = target.Statuses.Count - 1; i >= 0 && removed < Math.Max(1, op.Count); i--)
                {
                    var isDebuff = IsDebuff(target.Statuses[i].Kind);
                    if (isDebuff == wantDebuff)
                    {
                        var kind = target.Statuses[i].Kind;
                        target.Statuses.RemoveAt(i);
                        removed++;
                        RecordLog(battle, tickEvents, $"  -> [{FormatStatusPtBr(kind)}] removido de {target.Name}.");
                    }
                }
                return 0;
            }

            case EffectOp.Lifesteal:
            {
                if (accumulatedDamage > 0 && op.Percent > 0)
                {
                    var heal = Math.Max(1, (int)Math.Round(accumulatedDamage * op.Percent));
                    actor.Hp = Math.Min(actor.MaxHp, actor.Hp + heal);
                    RecordLog(battle, tickEvents, $"  -> {actor.Name} drenou +{heal} HP.");
                }
                return 0;
            }

            case EffectOp.AtbShift:
            {
                var delta = Math.Clamp(op.Delta, -500, 500);
                target.Atb = Math.Clamp(target.Atb + delta, 0, StatsCalculator.AtbMax);
                var dir = delta >= 0 ? $"+{delta}" : delta.ToString();
                RecordLog(battle, tickEvents, $"  -> BTA de {target.Name} alterado em {dir}.");
                return 0;
            }

            case EffectOp.Shield:
            {
                var statVal = GetEffectiveStat(actor, op.ScalingStat);
                var shieldAmount = Math.Max(8, (int)Math.Round((statVal * 1.8 + actor.Level * 3) * op.Multiplier));
                target.ShieldHp += shieldAmount;
                RecordLog(battle, tickEvents, $"  -> {target.Name} ganhou Escudo de {shieldAmount} HP.");
                return 0;
            }

            case EffectOp.StatMod:
            {
                target.Statuses.Add(new ActiveStatusEffect
                {
                    Kind = op.Percent >= 0 ? StatusEffectKind.Haste : StatusEffectKind.Slow, // marcador leve + mod stat real
                    RemainingTurns = Math.Max(1, op.DurationTurns),
                    Potency = Math.Abs(op.Percent),
                    ModStat = op.ScalingStat,
                    StatPercent = op.Percent
                });
                var pct = (int)Math.Round(op.Percent * 100);
                var sign = pct >= 0 ? "+" : "";
                RecordLog(battle, tickEvents, $"  -> {op.ScalingStat.ToString().ToUpperInvariant()} de {target.Name} {sign}{pct}% ({op.DurationTurns}t).");
                return 0;
            }

            case EffectOp.ThreatMod:
            {
                var mult = op.Multiplier > 0 ? op.Multiplier : 1.0;
                actor.Threat = Math.Max(1.0, (actor.Threat * mult) + op.Flat);
                RecordLog(battle, tickEvents, $"  -> {actor.Name} provocou atenção dos inimigos!");
                return 0;
            }

            default:
                return 0;
        }
    }

    private static int ApplyDamageOperation(
        BattleState battle,
        CombatantState attacker,
        CombatantState target,
        EffectOperation op,
        Random rng,
        List<string> tickEvents,
        string? skillName)
    {
        // Esquiva (Blind aumenta chance de erro)
        var missChance = (target.Derived.EvadeChance * 0.5) + (attacker.HasStatus(StatusEffectKind.Blind) ? 0.30 : 0.0);
        if (rng.NextDouble() < Math.Min(0.75, missChance))
        {
            RecordLog(battle, tickEvents, $"{attacker.Name} errou o golpe em {target.Name}!");
            return 0;
        }

        double offensivePower;
        double defensivePower;
        if (op.DamageType == DamageType.Magical)
        {
            offensivePower = (attacker.Derived.Matk + GetEffectiveStat(attacker, op.ScalingStat)) * 0.55;
            defensivePower = target.Derived.Mdef * 0.75;
        }
        else
        {
            offensivePower = (attacker.Derived.Atk + GetEffectiveStat(attacker, op.ScalingStat)) * 0.55;
            defensivePower = target.Derived.Def * 0.80;
        }

        var baseDamage = Math.Max(3.0, ((offensivePower * 2.1) - defensivePower) * Math.Max(0.25, op.Multiplier));
        var variance = 0.90 + (rng.NextDouble() * 0.20);
        var isCrit = rng.NextDouble() < attacker.Derived.CritChance;
        var damage = baseDamage * variance * (isCrit ? 1.65 : 1.0);

        if (target.IsDefending)
            damage *= 0.55;
        if (op.DamageType == DamageType.Physical && target.HasStatus(StatusEffectKind.Barrier))
            damage *= 0.65;
        if (op.DamageType == DamageType.Magical && target.HasStatus(StatusEffectKind.MBarrier))
            damage *= 0.65;

        var finalDamage = Math.Max(1, (int)Math.Round(damage));
        var absorbed = 0;
        if (target.ShieldHp > 0)
        {
            absorbed = Math.Min(target.ShieldHp, finalDamage);
            target.ShieldHp -= absorbed;
            finalDamage -= absorbed;
        }

        target.Hp = Math.Max(0, target.Hp - finalDamage);
        attacker.Threat += finalDamage + absorbed;

        var critTag = isCrit ? " [CRÍTICO!]" : string.Empty;
        var shieldTag = absorbed > 0 ? $" (Escudo -{absorbed})" : string.Empty;
        var defTag = target.IsDefending ? " (Defendido)" : string.Empty;
        var actionLabel = skillName is null ? "golpeou" : $"atingiu ({skillName})";

        RecordLog(battle, tickEvents, $"{attacker.Name} {actionLabel} {target.Name} causando {finalDamage} de dano{critTag}{shieldTag}{defTag}.");

        // Dispara passivas reativas
        TriggerPassives(battle, attacker, target, PassiveTriggerEvent.OnHit, rng, tickEvents);
        if (isCrit)
            TriggerPassives(battle, attacker, target, PassiveTriggerEvent.OnCrit, rng, tickEvents);
        if (finalDamage > 0 && target.IsAlive)
            TriggerPassives(battle, target, attacker, PassiveTriggerEvent.OnDamaged, rng, tickEvents);

        if (!target.IsAlive)
        {
            RecordLog(battle, tickEvents, $"{target.Name} foi derrotado!");
            TriggerPassives(battle, attacker, target, PassiveTriggerEvent.OnKill, rng, tickEvents);
        }

        return finalDamage;
    }

    private static void TriggerPassives(
        BattleState battle,
        CombatantState owner,
        CombatantState other,
        PassiveTriggerEvent triggerEvent,
        Random rng,
        List<string> tickEvents)
    {
        if (!owner.IsAlive)
            return;

        foreach (var skill in owner.Skills.Where(s => s.Kind == SkillKind.Passive))
        {
            foreach (var op in skill.Effects.Where(e => e.Op == EffectOp.PassiveTrigger && e.TriggerEvent == triggerEvent))
            {
                if (op.TriggeredEffects is null || op.TriggeredEffects.Count == 0)
                    continue;
                if (rng.NextDouble() > op.Chance)
                    continue;

                RecordLog(battle, tickEvents, $"[Passiva: {skill.Name}] ativada em {owner.Name}!");
                foreach (var sub in op.TriggeredEffects)
                {
                    var subTarget = sub.Op is EffectOp.Heal or EffectOp.RestoreMp or EffectOp.Shield || (sub.Op == EffectOp.AtbShift && sub.Delta > 0)
                        ? owner
                        : other;
                    if (subTarget.IsAlive)
                    {
                        ExecuteOperation(battle, owner, subTarget, sub, 0, rng, tickEvents, skill.Name);
                    }
                }
            }
        }
    }

    private static void ProcessTurnStartEffects(BattleState battle, CombatantState actor, Random rng, List<string> tickEvents)
    {
        foreach (var status in actor.Statuses.ToList())
        {
            if (status.RemainingTurns <= 0)
                continue;

            if (status.Kind == StatusEffectKind.Regen)
            {
                var heal = Math.Max(3, (int)Math.Round(actor.MaxHp * Math.Max(0.05, status.Potency)));
                actor.Hp = Math.Min(actor.MaxHp, actor.Hp + heal);
                RecordLog(battle, tickEvents, $"[Regen] {actor.Name} recuperou +{heal} HP.");
            }
            else if (status.Kind is StatusEffectKind.Poison or StatusEffectKind.Burn)
            {
                var dot = Math.Max(3, (int)Math.Round(actor.MaxHp * Math.Max(0.06, status.Potency)));
                actor.Hp = Math.Max(0, actor.Hp - dot);
                RecordLog(battle, tickEvents, $"[{FormatStatusPtBr(status.Kind)}] {actor.Name} sofreu {dot} de dano.");
                if (!actor.IsAlive)
                {
                    RecordLog(battle, tickEvents, $"{actor.Name} sucumbiu a {FormatStatusPtBr(status.Kind)}!");
                    return;
                }
            }
        }

        TriggerPassives(battle, actor, actor, PassiveTriggerEvent.OnTurnStart, rng, tickEvents);
    }

    private static double GetAtbSpeedMultiplier(CombatantState combatant)
    {
        if (combatant.HasStatus(StatusEffectKind.Stop))
            return 0.0;

        var mult = 1.0;
        if (combatant.HasStatus(StatusEffectKind.Haste))
            mult *= 1.50;
        if (combatant.HasStatus(StatusEffectKind.Slow))
            mult *= 0.60;
        return mult;
    }

    private static int GetEffectiveStat(CombatantState combatant, StatKind stat)
    {
        double baseVal = combatant.Stats.Get(stat);
        var pctBonus = combatant.Statuses
            .Where(s => s.RemainingTurns > 0 && s.ModStat == stat)
            .Sum(s => s.StatPercent);
        return Math.Max(1, (int)Math.Round(baseVal * (1.0 + pctBonus)));
    }

    private static void ApplyOrRefreshStatus(CombatantState target, ActiveStatusEffect incoming)
    {
        var existing = target.Statuses.FirstOrDefault(s => s.Kind == incoming.Kind && s.ModStat == null);
        if (existing is not null)
        {
            existing.RemainingTurns = Math.Max(existing.RemainingTurns, incoming.RemainingTurns);
        }
        else
        {
            target.Statuses.Add(incoming);
        }
    }

    private static void TickDownStatus(CombatantState combatant, StatusEffectKind kind, BattleState battle, List<string> tickEvents)
    {
        var st = combatant.Statuses.FirstOrDefault(s => s.Kind == kind);
        if (st is null)
            return;

        st.RemainingTurns--;
        if (st.RemainingTurns <= 0)
        {
            combatant.Statuses.Remove(st);
            RecordLog(battle, tickEvents, $"[{FormatStatusPtBr(kind)}] dissipou-se de {combatant.Name}.");
        }
    }

    private static void DecrementTurnStatuses(CombatantState combatant)
    {
        for (var i = combatant.Statuses.Count - 1; i >= 0; i--)
        {
            combatant.Statuses[i].RemainingTurns--;
            if (combatant.Statuses[i].RemainingTurns <= 0)
            {
                combatant.Statuses.RemoveAt(i);
            }
        }
    }

    private static List<CombatantState> ResolveSkillTargets(
        BattleState battle,
        CombatantState actor,
        SkillTarget targetMode,
        string? preferredTargetId)
    {
        var enemySide = OppositeSide(actor.Side);
        return targetMode switch
        {
            SkillTarget.Self => [actor],
            SkillTarget.AllEnemies => battle.Combatants.Where(c => c.Side == enemySide && c.IsAlive).ToList(),
            SkillTarget.AllAllies => battle.Combatants.Where(c => c.Side == actor.Side && c.IsAlive).ToList(),
            SkillTarget.SingleAlly => ResolveSingleTarget(battle, actor.Side, preferredTargetId) is { } a ? [a] : [actor],
            _ => ResolveSingleTarget(battle, enemySide, preferredTargetId) is { } e ? [e] : []
        };
    }

    private static CombatantState? ResolveSingleTarget(BattleState battle, CombatantSide targetSide, string? preferredId)
    {
        if (!string.IsNullOrWhiteSpace(preferredId))
        {
            var preferred = battle.Combatants.FirstOrDefault(c => c.Id == preferredId && c.Side == targetSide && c.IsAlive);
            if (preferred is not null)
                return preferred;
        }

        return battle.Combatants.FirstOrDefault(c => c.Side == targetSide && c.IsAlive);
    }

    private static CombatantState PickTargetByThreat(List<CombatantState> candidates, Random rng)
    {
        var total = candidates.Sum(c => Math.Max(1.0, c.Threat));
        var roll = rng.NextDouble() * total;
        double acc = 0;
        foreach (var c in candidates)
        {
            acc += Math.Max(1.0, c.Threat);
            if (roll <= acc)
                return c;
        }
        return candidates[0];
    }

    private static CombatantSide OppositeSide(CombatantSide side) =>
        side == CombatantSide.Allies ? CombatantSide.Enemies : CombatantSide.Allies;

    private static bool IsDebuff(StatusEffectKind kind) => kind is
        StatusEffectKind.Slow or StatusEffectKind.Stop or StatusEffectKind.Poison or
        StatusEffectKind.Burn or StatusEffectKind.Silence or StatusEffectKind.Blind or StatusEffectKind.Stun;

    public static string FormatStatusPtBr(StatusEffectKind kind) => kind switch
    {
        StatusEffectKind.Haste => "Haste",
        StatusEffectKind.Slow => "Lentidao",
        StatusEffectKind.Stop => "Stop",
        StatusEffectKind.Poison => "Veneno",
        StatusEffectKind.Burn => "Queimadura",
        StatusEffectKind.Regen => "Regen",
        StatusEffectKind.Barrier => "Barreira",
        StatusEffectKind.MBarrier => "MBarreira",
        StatusEffectKind.Silence => "Silencio",
        StatusEffectKind.Blind => "Cegueira",
        StatusEffectKind.Stun => "Atordoar",
        _ => kind.ToString()
    };

    private static void UpdateOutcome(BattleState battle, List<string> tickEvents)
    {
        if (battle.Outcome != BattleOutcome.Ongoing)
            return;

        var anyAllyAlive = battle.Combatants.Any(c => c.Side == CombatantSide.Allies && c.IsAlive);
        var anyEnemyAlive = battle.Combatants.Any(c => c.Side == CombatantSide.Enemies && c.IsAlive);

        if (!anyEnemyAlive)
        {
            battle.Outcome = BattleOutcome.AlliesWon;
            RecordLog(battle, tickEvents, "Vitória! Todos os inimigos foram derrotados.");
        }
        else if (!anyAllyAlive)
        {
            battle.Outcome = BattleOutcome.EnemiesWon;
            RecordLog(battle, tickEvents, "Derrota! Todos os aliados caíram em combate.");
        }
    }

    private static void RecordLog(BattleState battle, List<string> tickEvents, string text)
    {
        battle.AddLog(text);
        tickEvents.Add(text);
    }
}
