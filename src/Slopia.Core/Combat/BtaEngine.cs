using Slopia.Core.Combat.ClassMechanics;
using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Combat;

/// <summary>
/// Motor determinístico de Combate BTA (Batalha em Tempo Ativo) multiplayer + Executor da Effect DSL v1.
/// Executado exclusivamente pelo servidor a cada tick (20 Hz).
/// </summary>
public static partial class BtaEngine
{
    public const int AntiAfkTicks = 300; // 15s a 20 Hz
    public const int MaxQueuedActions = 3;

    public static bool ClearActionQueue(BattleState battle, string combatantId)
    {
        if (battle.Outcome != BattleOutcome.Ongoing)
            return false;

        var actor = battle.Combatants.FirstOrDefault(c => c.Id == combatantId && c.IsAlive);
        if (actor is null)
            return false;

        actor.ActionQueue.Clear();
        actor.SyncLegacyQueuedFields();
        return true;
    }

    public static bool QueueAction(
        BattleState battle,
        string combatantId,
        BattleActionType action,
        string? targetId,
        string? skillId = null,
        bool clearQueueFirst = false)
    {
        if (battle.Outcome != BattleOutcome.Ongoing)
            return false;

        var actor = battle.Combatants.FirstOrDefault(c => c.Id == combatantId && c.IsAlive);
        if (actor is null)
            return false;

        if (action == BattleActionType.None)
        {
            actor.ActionQueue.Clear();
            actor.SyncLegacyQueuedFields();
            return true;
        }

        string label;
        if (action == BattleActionType.UseSkill)
        {
            var skill = actor.Skills.FirstOrDefault(s => s.Kind == SkillKind.Active && s.Id.Equals(skillId, StringComparison.OrdinalIgnoreCase));
            if (skill is null)
                return false;
            label = skill.Name;
        }
        else if (action == BattleActionType.UseItem)
        {
            if (string.IsNullOrWhiteSpace(skillId))
                return false;
            var consumable = actor.BattleConsumables.FirstOrDefault(i => i.ItemId.Equals(skillId, StringComparison.OrdinalIgnoreCase));
            if (consumable is null)
                return false;
            // Anti-duplicação: o mesmo item único não pode ser enfileirado duas vezes na fila BTA!
            if (!clearQueueFirst && actor.ActionQueue.Any(q => q.Action == BattleActionType.UseItem && string.Equals(q.SkillId, skillId, StringComparison.OrdinalIgnoreCase)))
                return false;
            label = consumable.Name;
        }
        else
        {
            label = action switch
            {
                BattleActionType.Attack => "Atacar",
                BattleActionType.Defend => "Defender",
                BattleActionType.Flee => "Fugir",
                BattleActionType.Interrupt => "Interromper",
                _ => action.ToString()
            };
        }

        if (clearQueueFirst)
        {
            actor.ActionQueue.Clear();
        }

        var entry = new QueuedBattleAction(action, targetId, skillId, label);

        // Interrupção de Telegraph tem prioridade tática: fura para a frente da fila (mantendo limite de 3)
        if (action == BattleActionType.Interrupt && battle.ActiveTelegraph is not null)
        {
            actor.ActionQueue.Insert(0, entry);
            while (actor.ActionQueue.Count > MaxQueuedActions)
            {
                actor.ActionQueue.RemoveAt(actor.ActionQueue.Count - 1);
            }
        }
        else
        {
            if (actor.ActionQueue.Count >= MaxQueuedActions)
                return false;
            actor.ActionQueue.Add(entry);
        }

        actor.SyncLegacyQueuedFields();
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
        ally.ActionQueue.Clear();
        ally.SyncLegacyQueuedFields();
        battle.Combatants.Add(ally);
        InitializeCombatantV6(battle, ally);
        battle.AddLog($">>> {ally.Name} entrou na batalha para ajudar!");
        return true;
    }

    public static List<string> AdvanceTick(BattleState battle, Random rng)
    {
        var tickEvents = new List<string>();
        if (battle.Outcome != BattleOutcome.Ongoing)
            return tickEvents;

        if (battle.Tick == 0)
            InitializeBattleV6(battle, rng);

        battle.Tick++;

        // Avança conjuração de Telegraph de Raid Boss (ex: [CONJURANDO: CATACLISMO 60%])
        AdvanceBossTelegraph(battle, rng, tickEvents);
        UpdateOutcome(battle, tickEvents);
        if (battle.Outcome != BattleOutcome.Ongoing)
            return tickEvents;

        foreach (var combatant in battle.Combatants)
        {
            if (!combatant.IsAlive)
                continue;

            // Boss canalizando Telegraph não acumula BTA paralelo
            if (battle.ActiveTelegraph is not null && battle.ActiveTelegraph.CasterId == combatant.Id)
                continue;

            var speedMult = GetAtbSpeedMultiplier(combatant, battle);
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
            else if (combatant.IsPlayer && combatant.ActionQueue.Count == 0 && combatant.QueuedAction == BattleActionType.None)
            {
                combatant.AfkTicksAtFullAtb++;
                if (combatant.AfkTicksAtFullAtb >= AntiAfkTicks)
                {
                    combatant.ActionQueue.Add(new QueuedBattleAction(BattleActionType.Defend, null, null, "Defender"));
                    combatant.SyncLegacyQueuedFields();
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
            else if (actor.ActionQueue.Count > 0 || actor.QueuedAction != BattleActionType.None)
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
            if (actor.ActionQueue.Count > 0)
                actor.ActionQueue.RemoveAt(0);
            actor.SyncLegacyQueuedFields();
            DecrementTurnStatuses(actor, battle, tickEvents, rng);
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

        DecrementTurnStatuses(actor, battle, tickEvents, rng);
    }

    private static void ExecutePlayerTurn(BattleState battle, CombatantState actor, Random rng, List<string> tickEvents)
    {
        BattleActionType action;
        string? targetId;
        string? skillId;

        if (actor.ActionQueue.Count > 0)
        {
            var next = actor.ActionQueue[0];
            actor.ActionQueue.RemoveAt(0);
            action = next.Action;
            targetId = next.TargetId;
            skillId = next.SkillId;
        }
        else
        {
            action = actor.QueuedAction;
            targetId = actor.QueuedTargetId;
            skillId = actor.QueuedSkillId;
        }

        actor.SyncLegacyQueuedFields();
        actor.AfkTicksAtFullAtb = 0;

        switch (action)
        {
            case BattleActionType.Attack:
                actor.IsDefending = false;
                var target = ResolveSingleTarget(battle, OppositeSide(actor.Side), targetId);
                if (target is not null)
                {
                    var atkMod = InvokeClassEnginesBeforeAction(battle, actor, null, target, rng, tickEvents);
                    actor.PendingActionMod = atkMod;
                    try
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
                    finally
                    {
                        actor.PendingActionMod = null;
                    }
                    actor.Atb = atkMod.BonusAtbAfterAction > 0 ? Math.Min(StatsCalculator.AtbMax, atkMod.BonusAtbAfterAction) : 0;
                }
                else
                {
                    actor.Atb = 0;
                }
                break;

            case BattleActionType.Defend:
                actor.IsDefending = true;
                actor.Atb = 0;
                battle.AddVisualEvent(actor.Id, actor.Id, "defend", 0, false, "DEFESA", ElementType.Physical);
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
                actor.Atb = 0; // Consome o turno antes dos efeitos para preservar bônus de BTA (Overdrive, TimeRewind, AtbShift)!
                ExecuteSkill(battle, actor, skillId, targetId, rng, tickEvents);
                break;

            case BattleActionType.UseItem:
                actor.IsDefending = false;
                actor.Atb = 0;
                ExecuteBattleItem(battle, actor, skillId, targetId, rng, tickEvents);
                break;

            case BattleActionType.Interrupt:
                actor.IsDefending = false;
                var preferredIntTarget = battle.ActiveTelegraph?.CasterId ?? targetId;
                var intTarget = ResolveSingleTarget(battle, OppositeSide(actor.Side), preferredIntTarget);
                if (intTarget is not null)
                {
                    ApplyDamageOperation(battle, actor, intTarget, new EffectOperation
                    {
                        Op = EffectOp.Damage,
                        ScalingStat = StatKind.Dex,
                        Multiplier = 0.65,
                        DamageType = DamageType.Physical,
                        Element = ElementType.Physical
                    }, rng, tickEvents, skillName: "Quebra-Cast");

                    if (TryInterruptActiveTelegraph(battle, actor, intTarget, tickEvents))
                    {
                        actor.Atb = 150; // Bônus de ritmo tático por interrupção bem-sucedida!
                    }
                    else
                    {
                        intTarget.Atb = Math.Max(0, intTarget.Atb - 120);
                        RecordLog(battle, tickEvents, $"  -> Golpe disruptivo atrasou BTA de {intTarget.Name} (-120).");
                        actor.Atb = 0;
                    }
                }
                else
                {
                    actor.Atb = 0;
                }
                break;
        }
    }

    private static void ExecuteBattleItem(
        BattleState battle,
        CombatantState actor,
        string? itemId,
        string? targetId,
        Random rng,
        List<string> tickEvents)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            RecordLog(battle, tickEvents, $"{actor.Name} tentou usar um consumível inválido.");
            return;
        }

        var idx = actor.BattleConsumables.FindIndex(i => i.ItemId.Equals(itemId, StringComparison.OrdinalIgnoreCase));
        if (idx < 0)
        {
            RecordLog(battle, tickEvents, $"{actor.Name} não possui mais esse consumível na mochila!");
            return;
        }

        var item = actor.BattleConsumables[idx];
        // Remove imediatamente do estado da batalha e registra consumo autoritativo para o WorldSimulation remover do inventário + SQLite
        actor.BattleConsumables.RemoveAt(idx);
        battle.PendingConsumedItems.Add((actor.Id, item.ItemId));

        var effectsApplied = new List<string>();

        if (item.RestoreHp > 0)
        {
            var before = actor.Hp;
            actor.Hp = Math.Min(actor.MaxHp, actor.Hp + item.RestoreHp);
            var healed = actor.Hp - before;
            battle.AddVisualEvent(actor.Id, actor.Id, "heal", healed, false, $"+{healed} Vida ({item.Name})", ElementType.Holy);
            effectsApplied.Add($"+{healed} Vida");
        }

        if (item.RestoreMp > 0)
        {
            var beforeMp = actor.Mp;
            actor.Mp = Math.Min(actor.MaxMp, actor.Mp + item.RestoreMp);
            var gained = actor.Mp - beforeMp;
            battle.AddVisualEvent(actor.Id, actor.Id, "buff", gained, false, $"+{gained} Mana ({item.Name})", ElementType.Arcane);
            effectsApplied.Add($"+{gained} Mana");
        }

        if (item.CleanseDebuffs)
        {
            var removed = actor.Statuses.RemoveAll(s =>
                s.Kind is StatusEffectKind.Poison or StatusEffectKind.Burn or StatusEffectKind.Silence
                    or StatusEffectKind.Blind or StatusEffectKind.Slow or StatusEffectKind.Stun);
            battle.AddVisualEvent(actor.Id, actor.Id, "buff", removed, false, $"Purificado ({item.Name})", ElementType.Holy);
            effectsApplied.Add(removed > 0 ? $"purificou {removed} debuff(s)" : "purificação");
        }

        if (item.BombDamage > 0)
        {
            var enemy = ResolveSingleTarget(battle, OppositeSide(actor.Side), targetId);
            if (enemy is not null)
            {
                var dmg = Math.Max(1, (int)Math.Round(item.BombDamage * (0.92 + rng.NextDouble() * 0.16)));
                enemy.Hp = Math.Max(0, enemy.Hp - dmg);
                actor.Threat += dmg * 0.9;
                battle.AddVisualEvent(actor.Id, enemy.Id, "hit", dmg, false, $"-{dmg} ({item.Name})", item.BombElement);
                effectsApplied.Add($"{dmg} dano em {enemy.Name}");
                if (enemy.IsAlive && item.BombElement == ElementType.Fire && rng.NextDouble() < 0.45)
                {
                    enemy.Statuses.RemoveAll(s => s.Kind == StatusEffectKind.Burn);
                    enemy.Statuses.Add(new ActiveStatusEffect
                    {
                        Kind = StatusEffectKind.Burn,
                        RemainingTurns = 2,
                        Potency = 0.08
                    });
                    effectsApplied.Add("Queimadura");
                }
            }
        }

        var detail = effectsApplied.Count > 0 ? string.Join(", ", effectsApplied) : "usado";
        RecordLog(battle, tickEvents, $"{actor.Name} usou [{item.Name}]: {detail}!");
    }

    private static void ExecuteMonsterTurn(BattleState battle, CombatantState monster, Random rng, List<string> tickEvents)
    {
        monster.IsDefending = false;
        var enemySide = OppositeSide(monster.Side);
        var livingTargets = battle.Combatants.Where(c => c.Side == enemySide && c.IsAlive).ToList();
        if (livingTargets.Count == 0)
            return;

        // Bosses de Raid/Masmorra: iniciam Telegraphs periódicos exigindo interrupção ou escudos!
        if (monster.IsRaidBoss && monster.PhaseScripts.Count > 0)
        {
            monster.BossTurnsExecuted++;
            if (battle.ActiveTelegraph is null && monster.BossTurnsExecuted % 2 == 0)
            {
                var phaseScript = monster.PhaseScripts.FirstOrDefault(p => p.PhaseNumber == monster.BossPhase)
                                  ?? monster.PhaseScripts[0];
                battle.ActiveTelegraph = new ActiveBossTelegraph
                {
                    CasterId = monster.Id,
                    CasterName = monster.Name,
                    SkillName = phaseScript.TelegraphSkillName,
                    Element = phaseScript.TelegraphElement,
                    DamageMultiplier = phaseScript.TelegraphMultiplier,
                    Interruptible = phaseScript.TelegraphInterruptible,
                    ChargeTicks = 0,
                    MaxChargeTicks = 80
                };
                monster.Atb = 0;
                RecordLog(battle, tickEvents, $"[CONJURANDO: {phaseScript.TelegraphSkillName} 0%] {monster.Name} prepara ataque devastador! Use [0] Interromper!");
                return;
            }
        }

        // Escolha de alvo ponderada por Threat (Tanques com ThreatMod seguram Aggro em Raids!)
        var target = monster.IsRaidBoss
            ? PickBossTargetByThreat(livingTargets, rng)
            : PickTargetByThreat(livingTargets, rng);

        // Chance de usar skill DSL (maior para Bosses de Raid)
        var skillChance = monster.IsRaidBoss ? 0.65 : 0.40;
        var usableSkills = monster.Skills
            .Where(s => s.Kind == SkillKind.Active && monster.Mp >= s.MpCost)
            .ToList();

        if (usableSkills.Count > 0 && !monster.HasStatus(StatusEffectKind.Silence) && rng.NextDouble() < skillChance)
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
                Multiplier = monster.IsRaidBoss ? 1.15 : 1.0,
                DamageType = DamageType.Physical,
                Element = ElementType.Physical
            }, rng, tickEvents, skillName: null);
        }

        monster.Atb = 0;
    }

    private static void AdvanceBossTelegraph(BattleState battle, Random rng, List<string> tickEvents)
    {
        var tele = battle.ActiveTelegraph;
        if (tele is null)
            return;

        var caster = battle.Combatants.FirstOrDefault(c => c.Id == tele.CasterId);
        if (caster is null || !caster.IsAlive)
        {
            battle.ActiveTelegraph = null;
            return;
        }

        tele.ChargeTicks++;
        if (tele.ChargeTicks == tele.MaxChargeTicks / 2)
        {
            RecordLog(battle, tickEvents, $"[CONJURANDO: {tele.SkillName} 50%] Interrompa ([0]) ou defenda-se!");
            return;
        }

        if (tele.ChargeTicks < tele.MaxChargeTicks)
            return;

        // Dispara ataque Telegraph em área!
        battle.ActiveTelegraph = null;
        caster.Atb = 0;
        var enemySide = OppositeSide(caster.Side);
        var targets = battle.Combatants.Where(c => c.Side == enemySide && c.IsAlive).ToList();
        RecordLog(battle, tickEvents, $"[TELEGRAPH DISPARADO!] {caster.Name} liberou [{tele.SkillName}] sobre toda a arena!");

        foreach (var t in targets)
        {
            ApplyDamageOperation(battle, caster, t, new EffectOperation
            {
                Op = EffectOp.Damage,
                ScalingStat = StatKind.Mag,
                Multiplier = tele.DamageMultiplier,
                DamageType = DamageType.Magical,
                Element = tele.Element
            }, rng, tickEvents, tele.SkillName);
        }
    }

    private static bool TryInterruptActiveTelegraph(BattleState battle, CombatantState actor, CombatantState target, List<string> tickEvents)
    {
        var tele = battle.ActiveTelegraph;
        if (tele is null || tele.CasterId != target.Id || !tele.Interruptible)
            return false;

        battle.ActiveTelegraph = null;
        target.Atb = 0;
        battle.AddVisualEvent(actor.Id, target.Id, "interrupt", 0, true, "INTERROMPIDO!", ElementType.Arcane);
        RecordLog(battle, tickEvents, $"[INTERROMPIDO!] {actor.Name} quebrou [{tele.SkillName}] de {target.Name}!");
        return true;
    }

    private static void CheckBossPhaseTransitions(BattleState battle, CombatantState target, List<string> tickEvents)
    {
        if (!target.IsRaidBoss || !target.IsAlive || target.PhaseScripts.Count <= 1)
            return;

        var hpRatio = (double)target.Hp / Math.Max(1, target.MaxHp);
        var next = target.PhaseScripts
            .Where(p => p.PhaseNumber > target.BossPhase && hpRatio <= p.HpThresholdFraction)
            .OrderByDescending(p => p.PhaseNumber)
            .FirstOrDefault();

        if (next is null)
            return;

        target.BossPhase = next.PhaseNumber;
        if (!target.Skills.Any(s => s.Id.Equals(next.PhaseSignatureSkill.Id, StringComparison.OrdinalIgnoreCase)))
        {
            target.Skills.Add(next.PhaseSignatureSkill);
        }

        // Purifica 1 debuff na transição de fase
        var firstDebuff = target.Statuses.FirstOrDefault(s => IsDebuff(s.Kind));
        if (firstDebuff is not null)
            target.Statuses.Remove(firstDebuff);

        RecordLog(battle, tickEvents, $"=== [FASE {target.BossPhase}/{target.TotalBossPhases}: {next.PhaseName}] {next.TransitionNarration} ===");
    }

    private static CombatantState PickBossTargetByThreat(List<CombatantState> candidates, Random rng)
    {
        // 80% de chance de focar o líder de Threat/Aggro (dá protagonismo real ao Guardião/Tanque!)
        var ordered = candidates.OrderByDescending(c => c.Threat).ToList();
        if (ordered.Count == 1 || rng.NextDouble() < 0.80)
            return ordered[0];
        return PickTargetByThreat(ordered, rng);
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

        var baseMpCost = (actor.BindingVowTurns > 0 && actor.ActiveVow == BindingVowKind.GlassCannonOverclock)
            ? Math.Max(0, skill.MpCost / 2)
            : skill.MpCost;
        var vowDiscount = GetBuildVowMpDiscount(actor);
        var effectiveMpCost = Math.Max(0, (int)Math.Round(baseMpCost * (1.0 - vowDiscount)));
        var isSetupSkill = skill.Effects.Any(e => e.Op is EffectOp.ComboTagApply or EffectOp.MarkTarget or EffectOp.ClassModeShift or EffectOp.PhenomenonSeed);
        if (isSetupSkill && actor.NextSetupZeroMp)
        {
            effectiveMpCost = 0;
            actor.NextSetupZeroMp = false;
        }

        var targets = ResolveSkillTargets(battle, actor, skill.Target, preferredTargetId);
        if (targets.Count == 0)
            return;

        var actionMod = InvokeClassEnginesBeforeAction(battle, actor, skill, targets.FirstOrDefault(), rng, tickEvents);
        effectiveMpCost = Math.Max(0, (int)Math.Round(effectiveMpCost * actionMod.MpCostMultiplier));

        if (actor.Mp < effectiveMpCost)
        {
            RecordLog(battle, tickEvents, $"{actor.Name} não tem MP suficiente para {skill.Name} (precisa de {effectiveMpCost} MP).");
            return;
        }

        actor.Mp -= effectiveMpCost;
        if (battle.IsPvp && actor.Innate is not null && skill.Id.Equals(actor.Innate.CoreSkill.Id, StringComparison.OrdinalIgnoreCase))
        {
            battle.RevealPvpFact(actor.Id, "name");
            battle.RevealPvpFact(actor.Id, "resource");
        }

        RecordLog(battle, tickEvents, $"{actor.Name} usou [{skill.Name}]!");
        var skillFx = ResolveSkillVisualFx(skill);

        var prevCasting = battle.CurrentCastingSkill;
        battle.CurrentCastingSkill = skill;
        actor.PendingActionMod = actionMod;
        try
        {
            ExecuteSkillEffectsPass(battle, actor, skill, targets, rng, tickEvents, skillFx, isEcho: false);
            actor.LastActionWasSetup = isSetupSkill;
            if (actionMod.BonusAtbAfterAction > 0)
                actor.Atb = Math.Min(StatsCalculator.AtbMax, actor.Atb + actionMod.BonusAtbAfterAction);
        }
        finally
        {
            actor.PendingActionMod = null;
            battle.CurrentCastingSkill = prevCasting;
        }

        // Mecânica Complexa: Eco Recursivo (EchoLoop) repete automaticamente a próxima habilidade ativa com custo 0 de Mana!
        if (actor.IsAlive && actor.EchoLoopTurns > 0 && !skill.Effects.Any(e => e.Op == EffectOp.EchoLoop))
        {
            actor.EchoLoopTurns--;
            var echoPot = Math.Clamp(actor.EchoPotency > 0 ? actor.EchoPotency : 0.65, 0.40, 0.90);
            var echoTargets = ResolveSkillTargets(battle, actor, skill.Target, preferredTargetId);
            if (echoTargets.Count > 0)
            {
                var scaledEchoSkill = new SkillDefinition
                {
                    Id = $"{skill.Id}_echo",
                    Name = $"Eco: {skill.Name}",
                    Description = skill.Description,
                    Kind = skill.Kind,
                    Target = skill.Target,
                    Element = skill.Element,
                    MpCost = 0,
                    VisualFx = "chrono",
                    Effects = skill.Effects.Select(e => new EffectOperation
                    {
                        Op = e.Op,
                        ScalingStat = e.ScalingStat,
                        Multiplier = Math.Round(e.Multiplier * echoPot, 2),
                        DamageType = e.DamageType,
                        Element = e.Element,
                        Amount = Math.Max(1, (int)Math.Round(e.Amount * echoPot)),
                        Percent = Math.Round(e.Percent * echoPot, 2),
                        Flat = (int)Math.Round(e.Flat * echoPot),
                        Status = e.Status,
                        Chance = e.Chance,
                        DurationTurns = e.DurationTurns,
                        Potency = Math.Round(e.Potency * echoPot, 2),
                        DispelKind = e.DispelKind,
                        Count = e.Count,
                        Delta = (int)Math.Round(e.Delta * echoPot),
                        SummonName = e.SummonName,
                        TransformName = e.TransformName,
                        DomainName = e.DomainName,
                        DomainRule = e.DomainRule,
                        ArenaTheme = e.ArenaTheme,
                        DeityAspect = e.DeityAspect,
                        DeityName = e.DeityName,
                        TrapKind = e.TrapKind,
                        TrapName = e.TrapName,
                        CaptureMode = e.CaptureMode,
                        VowKind = e.VowKind,
                        SealName = e.SealName
                    }).ToList(),
                    Tags = [.. skill.Tags]
                };
                battle.AddVisualEvent(actor.Id, actor.Id, "chrono", (int)(echoPot * 100), true, $"ECO RECURSIVO ({(int)(echoPot * 100)}%)!", skill.Element);
                RecordLog(battle, tickEvents, $"[ECO RECURSIVO!] {actor.Name} repetiu [{skill.Name}] automaticamente sem custo de Mana!");
                ExecuteSkillEffectsPass(battle, actor, scaledEchoSkill, echoTargets, rng, tickEvents, "chrono", isEcho: true);
            }
        }
    }

    private static void ExecuteSkillEffectsPass(
        BattleState battle,
        CombatantState actor,
        SkillDefinition skill,
        List<CombatantState> targets,
        Random rng,
        List<string> tickEvents,
        string skillFx,
        bool isEcho)
    {
        var totalDamageDealt = 0;
        var executedArenaOps = new HashSet<int>();
        foreach (var target in targets)
        {
            if (!target.IsAlive)
                continue;

            for (var opIdx = 0; opIdx < skill.Effects.Count; opIdx++)
            {
                var op = skill.Effects[opIdx];
                if (op.Op is EffectOp.DomainExpand or EffectOp.DivineIntervention or EffectOp.SetTrap or EffectOp.Summon or EffectOp.SummonCaptured or EffectOp.Transform or EffectOp.GainCharge or EffectOp.SoulLink or EffectOp.BindingVow or EffectOp.AdaptiveWheel or EffectOp.EchoLoop or EffectOp.PhaseShiftRule)
                {
                    if (!executedArenaOps.Add(opIdx))
                        continue;
                }

                if (!target.IsAlive && op.Op is not (EffectOp.Lifesteal or EffectOp.ThreatMod or EffectOp.RestoreMp or EffectOp.Summon or EffectOp.SummonCaptured or EffectOp.Transform or EffectOp.GainCharge or EffectOp.DomainExpand or EffectOp.CounterStance or EffectOp.DivineIntervention or EffectOp.SetTrap or EffectOp.BindingVow or EffectOp.AdaptiveWheel or EffectOp.EchoLoop or EffectOp.PhaseShiftRule))
                    continue;

                if (isEcho && op.Op is EffectOp.EchoLoop or EffectOp.BindingVow or EffectOp.AdaptiveWheel)
                    continue;

                totalDamageDealt += ExecuteOperation(battle, actor, target, op, totalDamageDealt, rng, tickEvents, skill.Name, skillFx);
            }
        }
    }

    private static string ResolveSkillVisualFx(SkillDefinition skill)
    {
        if (!string.IsNullOrWhiteSpace(skill.VisualFx))
            return skill.VisualFx.Trim().ToLowerInvariant();

        if (skill.Tags.Any(t => t.Equals("anomalia", StringComparison.OrdinalIgnoreCase)))
            return "anomaly";
        if (skill.Effects.Any(e => e.Op == EffectOp.DivineIntervention))
            return "divine";
        if (skill.Effects.Any(e => e.Op == EffectOp.SetTrap))
            return "trap";
        if (skill.Effects.Any(e => e.Op == EffectOp.CaptureMonster))
            return "capture";
        if (skill.Effects.Any(e => e.Op == EffectOp.DomainBreak))
            return "anomaly";
        if (skill.Effects.Any(e => e.Op == EffectOp.SummonCaptured))
            return "summon";
        if (skill.Effects.Any(e => e.Op == EffectOp.GravityCrush))
            return "domain";
        if (skill.Effects.Any(e => e.Op == EffectOp.ManaBurn))
            return "devour";
        if (skill.Effects.Any(e => e.Op == EffectOp.ReflectShield))
            return "shield";
        if (skill.Effects.Any(e => e.Op == EffectOp.ArmorBreak))
            return "slash";
        if (skill.Effects.Any(e => e.Op == EffectOp.StatusDetonate))
            return "meteor";
        if (skill.Effects.Any(e => e.Op is EffectOp.TimeRewind or EffectOp.Overdrive))
            return "chrono";
        if (skill.Effects.Any(e => e.Op == EffectOp.SoulLink))
            return "heal";
        if (skill.Effects.Any(e => e.Op == EffectOp.DomainExpand))
            return "domain";
        if (skill.Effects.Any(e => e.Op == EffectOp.CounterStance))
            return "shield";
        if (skill.Effects.Any(e => e.Op == EffectOp.BloodPact))
            return "meteor";
        if (skill.Effects.Any(e => e.Op == EffectOp.ChainBounce))
            return "lightning";
        if (skill.Effects.Any(e => e.Op == EffectOp.CloneStrike))
            return "slash";
        if (skill.Effects.Any(e => e.Op == EffectOp.EquivalentExchange))
            return "domain";
        if (skill.Effects.Any(e => e.Op == EffectOp.Summon))
            return "summon";
        if (skill.Effects.Any(e => e.Op == EffectOp.Transform))
            return "transform";
        if (skill.Effects.Any(e => e.Op == EffectOp.StealSkill))
            return "devour";
        if (skill.Effects.Any(e => e.Op == EffectOp.AtbShift || (e.Op == EffectOp.ApplyStatus && e.Status is StatusEffectKind.Stop or StatusEffectKind.Haste or StatusEffectKind.Slow)))
            return "chrono";
        if (skill.Effects.Any(e => e.Op == EffectOp.Heal) && !skill.Effects.Any(e => e.Op == EffectOp.Damage))
            return "heal";
        if (skill.Effects.Any(e => e.Op == EffectOp.Shield) && !skill.Effects.Any(e => e.Op == EffectOp.Damage))
            return "shield";
        if (skill.Target == SkillTarget.AllEnemies && skill.Element is ElementType.Arcane or ElementType.Shadow)
            return "domain";
        if (skill.Element == ElementType.Lightning)
            return "lightning";
        if (skill.Element == ElementType.Fire && skill.Target == SkillTarget.AllEnemies)
            return "meteor";
        if (skill.Element == ElementType.Fire)
            return "fire";
        if (skill.Element == ElementType.Ice)
            return "ice";
        if (skill.Element is ElementType.Poison or ElementType.Shadow)
            return "curse";
        if (skill.Effects.Any(e => e.Op is EffectOp.Execute || (e.Op == EffectOp.Damage && e.DamageType == DamageType.Physical)))
            return "slash";
        return "magic";
    }

    private static int ExecuteOperation(
        BattleState battle,
        CombatantState actor,
        CombatantState target,
        EffectOperation op,
        int accumulatedDamage,
        Random rng,
        List<string> tickEvents,
        string? skillName,
        string? skillFx = null)
    {
        switch (op.Op)
        {
            case EffectOp.Damage:
                return ApplyDamageOperation(battle, actor, target, op, rng, tickEvents, skillName, skillFx);

            case EffectOp.Execute:
            {
                var hpRatio = target.MaxHp > 0 ? (double)target.Hp / target.MaxHp : 1.0;
                var threshold = Math.Clamp(op.Percent > 0 ? op.Percent : 0.30, 0.15, 0.55);
                var isExecute = hpRatio <= threshold;
                var effectiveMult = isExecute ? op.Multiplier * 2.0 : op.Multiplier;
                var execOp = new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = op.ScalingStat,
                    Multiplier = effectiveMult,
                    DamageType = op.DamageType,
                    Element = op.Element
                };
                var dmg = ApplyDamageOperation(battle, actor, target, execOp, rng, tickEvents, isExecute ? $"EXECUÇÃO: {skillName}" : skillName, isExecute ? "anomaly" : (skillFx ?? "slash"));
                if (isExecute && dmg > 0)
                {
                    battle.AddVisualEvent(actor.Id, target.Id, "slash", dmg, true, $"EXECUÇÃO -{dmg}!", op.Element);
                }
                return dmg;
            }

            case EffectOp.Heal:
            {
                if ((target.BindingVowTurns > 0 && target.ActiveVow == BindingVowKind.NoHealDoublePower) || IsDirectSelfHealForbidden(actor, target))
                {
                    RecordLog(battle, tickEvents, $"  -> [VOTO VINCULATIVO] {target.Name} abriu mão de autocura direta em troca de poder extremo!");
                    return 0;
                }
                var statVal = GetEffectiveStat(actor, op.ScalingStat);
                var formMult = 1.0 + actor.TransformDamageBonus;
                var amount = Math.Max(4, (int)Math.Round((statVal * 2.2 + actor.Level * 3) * op.Multiplier * formMult));
                var before = target.Hp;
                target.Hp = Math.Min(target.MaxHp, target.Hp + amount);
                var actual = target.Hp - before;
                var overheal = Math.Max(0, amount - actual);
                if (overheal > 0 && (op.Mutator == SkillMutatorKind.ConvertOverhealToShield || target.ActiveKeystones.Contains(KeystoneRuleKind.OverhealBecomesShield)))
                {
                    target.ShieldHp += overheal;
                }
                actor.Threat += actual * 0.5;
                battle.AddVisualEvent(actor.Id, target.Id, "heal", actual, false, $"+{actual} VIDA", ElementType.Holy);
                RecordLog(battle, tickEvents, $"  -> {target.Name} recuperou +{actual} de Vida.");
                return 0;
            }

            case EffectOp.RestoreMp:
            {
                var gain = op.Amount > 0 ? op.Amount : (int)Math.Round(target.MaxMp * op.Percent);
                var before = target.Mp;
                target.Mp = Math.Min(target.MaxMp, target.Mp + Math.Max(1, gain));
                var gained = target.Mp - before;
                if (gained > 0)
                    battle.AddVisualEvent(actor.Id, target.Id, "heal", gained, false, $"+{gained} MANA", ElementType.Arcane);
                RecordLog(battle, tickEvents, $"  -> {target.Name} recuperou +{gained} de Mana.");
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
                    var statusName = FormatStatusPtBr(op.Status);
                    var fxForStatus = op.Status is StatusEffectKind.Haste or StatusEffectKind.Slow or StatusEffectKind.Stop
                        ? "chrono"
                        : (IsDebuff(op.Status) ? "curse" : "shield");
                    battle.AddVisualEvent(actor.Id, target.Id, fxForStatus, 0, false, statusName.ToUpperInvariant(), op.Element);
                    RecordLog(battle, tickEvents, $"  -> {target.Name} recebeu [{statusName}] ({op.DurationTurns}t).");
                    if (op.Status is StatusEffectKind.Stun or StatusEffectKind.Silence)
                    {
                        TryInterruptActiveTelegraph(battle, actor, target, tickEvents);
                    }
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
                if (removed > 0)
                    battle.AddVisualEvent(actor.Id, target.Id, wantDebuff ? "heal" : "curse", removed, false, wantDebuff ? "PURIFICADO" : "DISSIPADO", ElementType.Holy);
                return 0;
            }

            case EffectOp.Lifesteal:
            {
                if (accumulatedDamage > 0 && op.Percent > 0)
                {
                    var heal = Math.Max(1, (int)Math.Round(accumulatedDamage * op.Percent));
                    actor.Hp = Math.Min(actor.MaxHp, actor.Hp + heal);
                    battle.AddVisualEvent(actor.Id, target.Id, "devour", heal, false, $"+{heal} DRENO", ElementType.Shadow);
                    RecordLog(battle, tickEvents, $"  -> {actor.Name} drenou +{heal} de Vida.");
                }
                return 0;
            }

            case EffectOp.AtbShift:
            {
                var delta = Math.Clamp(op.Delta, -500, 500);
                target.Atb = Math.Clamp(target.Atb + delta, 0, StatsCalculator.AtbMax);
                var dir = delta >= 0 ? $"+{delta}" : delta.ToString();
                battle.AddVisualEvent(actor.Id, target.Id, "chrono", delta, false, delta >= 0 ? $"ACELERAR {dir}" : $"ATRASAR {dir}", ElementType.Arcane);
                RecordLog(battle, tickEvents, $"  -> Ritmo BTA de {target.Name} alterado em {dir}.");
                if (delta <= -150)
                {
                    TryInterruptActiveTelegraph(battle, actor, target, tickEvents);
                }
                return 0;
            }

            case EffectOp.Shield:
            {
                var statVal = GetEffectiveStat(actor, op.ScalingStat);
                var shieldAmount = Math.Max(8, (int)Math.Round((statVal * 1.8 + actor.Level * 3) * op.Multiplier));
                target.ShieldHp += shieldAmount;
                battle.AddVisualEvent(actor.Id, target.Id, "shield", shieldAmount, false, $"+{shieldAmount} ESCUDO", ElementType.Holy);
                RecordLog(battle, tickEvents, $"  -> {target.Name} ganhou Escudo de {shieldAmount} de Vida.");
                return 0;
            }

            case EffectOp.StatMod:
            {
                target.Statuses.Add(new ActiveStatusEffect
                {
                    Kind = op.Percent >= 0 ? StatusEffectKind.Haste : StatusEffectKind.Slow,
                    RemainingTurns = Math.Max(1, op.DurationTurns),
                    Potency = Math.Abs(op.Percent),
                    ModStat = op.ScalingStat,
                    StatPercent = op.Percent
                });
                var pct = (int)Math.Round(op.Percent * 100);
                var sign = pct >= 0 ? "+" : "";
                var statPt = PtBrLabels.FormatStat(op.ScalingStat);
                battle.AddVisualEvent(actor.Id, target.Id, pct >= 0 ? "shield" : "curse", pct, false, $"{statPt} {sign}{pct}%", op.Element);
                RecordLog(battle, tickEvents, $"  -> {statPt} de {target.Name} {sign}{pct}% ({op.DurationTurns}t).");
                return 0;
            }

            case EffectOp.ThreatMod:
            {
                var mult = op.Multiplier > 0 ? op.Multiplier : 1.0;
                actor.Threat = Math.Max(1.0, (actor.Threat * mult) + op.Flat);
                battle.AddVisualEvent(actor.Id, actor.Id, "shield", 0, false, "PROVOCAR!", ElementType.Physical);
                RecordLog(battle, tickEvents, $"  -> {actor.Name} provocou a atenção dos inimigos!");
                return 0;
            }

            case EffectOp.StealSkill:
            {
                // Mecânica de Devorador: rouba e copia uma habilidade ativa do alvo para esta batalha!
                if (rng.NextDouble() <= Math.Clamp(op.Chance, 0.15, 1.0))
                {
                    var stealable = target.Skills
                        .Where(s => s.Kind == SkillKind.Active &&
                                    !actor.Skills.Any(existing => existing.Id.Equals(s.Id, StringComparison.OrdinalIgnoreCase)))
                        .ToList();

                    if (stealable.Count > 0)
                    {
                        var stolen = stealable[rng.Next(stealable.Count)];
                        var copied = new SkillDefinition
                        {
                            Id = $"stolen_{stolen.Id}",
                            Name = $"[Roubada] {stolen.Name}",
                            Description = $"Técnica absorvida de {target.Name}: {stolen.Description}",
                            Kind = SkillKind.Active,
                            Target = stolen.Target,
                            Element = stolen.Element,
                            MpCost = Math.Max(6, stolen.MpCost),
                            AtbCost = 1000,
                            VisualFx = stolen.VisualFx,
                            Effects = [.. stolen.Effects],
                            Tags = [.. stolen.Tags, "devorador"]
                        };
                        if (!actor.Skills.Any(s => s.Id.Equals(copied.Id, StringComparison.OrdinalIgnoreCase)))
                        {
                            actor.Skills.Add(copied);
                            battle.AddVisualEvent(actor.Id, target.Id, "devour", 0, true, $"ROUBOU: {stolen.Name}!", ElementType.Arcane);
                            RecordLog(battle, tickEvents, $"[DEVORADOR!] {actor.Name} absorveu a essência de {target.Name} e aprendeu [{copied.Name}]!");
                        }
                    }
                    else
                    {
                        var mpGain = Math.Max(8, (int)Math.Round(actor.MaxMp * 0.15));
                        actor.Mp = Math.Min(actor.MaxMp, actor.Mp + mpGain);
                        battle.AddVisualEvent(actor.Id, target.Id, "devour", mpGain, false, $"+{mpGain} MANA", ElementType.Arcane);
                        RecordLog(battle, tickEvents, $"[DEVORADOR!] {actor.Name} absorveu essência de {target.Name} (+{mpGain} de Mana)!");
                    }
                }
                return 0;
            }

            case EffectOp.Summon:
            {
                var summonName = string.IsNullOrWhiteSpace(op.SummonName) ? "Espírito Invocado" : op.SummonName;
                var turns = Math.Clamp(op.DurationTurns, 2, 6);
                var existingSummons = battle.Combatants
                    .Where(c => c.IsSummon && c.OwnerId == actor.Id && c.IsAlive)
                    .ToList();

                if (existingSummons.Count >= 2)
                {
                    var refreshed = existingSummons[0];
                    refreshed.SummonRemainingTurns = Math.Max(refreshed.SummonRemainingTurns, turns);
                    refreshed.Hp = refreshed.MaxHp;
                    refreshed.Atb = Math.Min(StatsCalculator.AtbMax, refreshed.Atb + 350);
                    battle.AddVisualEvent(actor.Id, refreshed.Id, "summon", refreshed.MaxHp, false, $"FORTALECEU {refreshed.Name}!", op.Element);
                    RecordLog(battle, tickEvents, $"[INVOCAÇÃO!] {actor.Name} fortaleceu [{refreshed.Name}] ({turns} turnos)!");
                    return 0;
                }

                var mult = Math.Clamp(op.Multiplier, 0.45, 2.20);
                var sStats = new PrimaryStats(
                    Math.Max(4, (int)Math.Round(actor.Stats.Str * mult)),
                    Math.Max(4, (int)Math.Round(actor.Stats.Vit * mult)),
                    Math.Max(4, (int)Math.Round(actor.Stats.Mag * mult)),
                    Math.Max(4, (int)Math.Round(actor.Stats.Spr * mult)),
                    Math.Max(6, (int)Math.Round(actor.Stats.Dex * Math.Max(0.85, mult))),
                    Math.Max(4, actor.Stats.Lck));
                var sDerived = StatsCalculator.CalculateDerived(actor.Level, sStats);
                var isHealerSummon = op.Element == ElementType.Holy;

                var summon = new CombatantState
                {
                    Id = $"inv_{actor.Id}_{battle.Tick}_{existingSummons.Count + 1}",
                    Name = summonName,
                    Glyph = '&',
                    IsPlayer = false,
                    IsNpcAlly = true,
                    IsSummon = true,
                    OwnerId = actor.Id,
                    SummonRemainingTurns = turns,
                    Side = actor.Side,
                    Level = actor.Level,
                    Stats = sStats,
                    Derived = sDerived,
                    Hp = Math.Max(25, (int)Math.Round(sDerived.MaxHp * 0.65)),
                    MaxHp = Math.Max(25, (int)Math.Round(sDerived.MaxHp * 0.65)),
                    Mp = Math.Max(20, sDerived.MaxMp),
                    MaxMp = Math.Max(20, sDerived.MaxMp),
                    Atb = StatsCalculator.AtbMax * 0.55
                };

                summon.Skills.Add(isHealerSummon
                    ? new SkillDefinition
                    {
                        Id = $"{summon.Id}_luz",
                        Name = "Toque Restaurador",
                        Description = "Cura os aliados feridos.",
                        Kind = SkillKind.Active,
                        Target = SkillTarget.AllAllies,
                        Element = ElementType.Holy,
                        MpCost = 4,
                        VisualFx = "heal",
                        Effects = [new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = 0.85, Element = ElementType.Holy }]
                    }
                    : new SkillDefinition
                    {
                        Id = $"{summon.Id}_golpe",
                        Name = "Investida Espiritual",
                        Description = "Ataque da criatura invocada.",
                        Kind = SkillKind.Active,
                        Target = SkillTarget.SingleEnemy,
                        Element = op.Element,
                        MpCost = 4,
                        VisualFx = op.Element == ElementType.Lightning ? "lightning" : (op.Element == ElementType.Fire ? "fire" : "magic"),
                        Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = op.ScalingStat, Multiplier = Math.Clamp(1.05 * mult, 0.85, 2.2), DamageType = op.DamageType, Element = op.Element }]
                    });

                battle.Combatants.Add(summon);
                battle.AddVisualEvent(actor.Id, summon.Id, "summon", summon.MaxHp, true, $"INVOCOU: {summonName}!", op.Element);
                RecordLog(battle, tickEvents, $"[INVOCAÇÃO!] {actor.Name} invocou [{summonName}] por {turns} turnos!");
                return 0;
            }

            case EffectOp.Transform:
            {
                var formName = string.IsNullOrWhiteSpace(op.TransformName) ? "Forma Desperta" : op.TransformName;
                var turns = Math.Clamp(op.DurationTurns, 2, 6);
                var bonus = Math.Clamp(op.Percent > 0 ? op.Percent : 0.30, 0.15, 0.85);
                actor.ActiveFormName = formName;
                actor.TransformRemainingTurns = turns;
                actor.TransformDamageBonus = bonus;

                var shieldGain = Math.Max(15, (int)Math.Round(actor.MaxHp * (0.18 + bonus * 0.25)));
                actor.ShieldHp += shieldGain;
                ApplyOrRefreshStatus(actor, new ActiveStatusEffect
                {
                    Kind = StatusEffectKind.Haste,
                    RemainingTurns = turns,
                    Potency = 0.30
                });

                battle.AddVisualEvent(actor.Id, actor.Id, "transform", (int)(bonus * 100), true, $"FORMA: {formName}!", op.Element);
                RecordLog(battle, tickEvents, $"[TRANSFORMAÇÃO!] {actor.Name} assumiu [{formName}] (+{(int)(bonus * 100)}% poder, +{shieldGain} Escudo por {turns}t)!");
                return 0;
            }

            case EffectOp.GainCharge:
            {
                var gain = Math.Clamp(op.Amount > 0 ? op.Amount : 1, 1, 3);
                var before = actor.ClassCharges;
                actor.ClassCharges = Math.Min(CombatantState.MaxClassCharges, actor.ClassCharges + gain);
                var added = actor.ClassCharges - before;
                if (added > 0)
                {
                    battle.AddVisualEvent(actor.Id, actor.Id, "charge", actor.ClassCharges, false, $"+{added} {actor.ResourceName.ToUpperInvariant()} ({actor.ClassCharges}/{CombatantState.MaxClassCharges})", op.Element);
                    RecordLog(battle, tickEvents, $"  -> {actor.Name} acumulou +{added} {actor.ResourceName} ({actor.ClassCharges}/{CombatantState.MaxClassCharges}).");
                }
                return 0;
            }

            case EffectOp.ConsumeCharge:
            {
                var spent = actor.ClassCharges;
                actor.ClassCharges = 0;
                var chargeBoost = 1.0 + (spent * 0.32);
                var isAllyTarget = target.Side == actor.Side;
                if (isAllyTarget)
                {
                    var statVal = GetEffectiveStat(actor, op.ScalingStat);
                    var healAmt = Math.Max(10, (int)Math.Round((statVal * 2.1 + actor.Level * 3) * op.Multiplier * chargeBoost));
                    var before = target.Hp;
                    target.Hp = Math.Min(target.MaxHp, target.Hp + healAmt);
                    var actual = target.Hp - before;
                    battle.AddVisualEvent(actor.Id, target.Id, "heal", actual, spent >= 2, $"LIBEROU ({spent}): +{actual} VIDA!", op.Element);
                    RecordLog(battle, tickEvents, $"  -> {actor.Name} consumiu {spent} {actor.ResourceName} curando {target.Name} em +{actual}!");
                    return 0;
                }

                var burstOp = new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = op.ScalingStat,
                    Multiplier = op.Multiplier * chargeBoost,
                    DamageType = op.DamageType,
                    Element = op.Element
                };
                var dmg = ApplyDamageOperation(battle, actor, target, burstOp, rng, tickEvents, spent > 0 ? $"{skillName} ({spent} cargas)" : skillName, spent >= 2 ? "anomaly" : (skillFx ?? "slash"));
                return dmg;
            }

            case EffectOp.DomainExpand:
            {
                var dName = string.IsNullOrWhiteSpace(op.DomainName) ? "Domínio Arcano" : op.DomainName;
                var dTurns = Math.Clamp(op.DurationTurns, 2, 6);
                var dPot = Math.Clamp(op.Potency > 0 ? op.Potency : 0.24, 0.12, 0.45);

                // Se já havia um domínio inimigo, ocorre um Choque de Domínios!
                if (battle.ActiveDomain is { RemainingTurns: > 0 } prev && prev.OwnerSide != actor.Side)
                {
                    RecordLog(battle, tickEvents, $"[CHOQUE DE DOMÍNIOS!] [{dName}] sobrepôs e estilhaçou [{prev.Name}]!");
                }

                battle.ActiveDomain = new ActiveArenaDomain
                {
                    Name = dName,
                    OwnerId = actor.Id,
                    OwnerSide = actor.Side,
                    Element = op.Element,
                    Potency = dPot,
                    RemainingTurns = dTurns,
                    Rule = op.DomainRule,
                    ArenaTheme = op.ArenaTheme
                };
                var ruleDesc = PtBrLabels.FormatDomainRule(op.DomainRule);
                battle.AddVisualEvent(actor.Id, actor.Id, "domain", dTurns, true, $"DOMÍNIO: {dName.ToUpperInvariant()}!", op.Element);
                RecordLog(battle, tickEvents, $"[EXPANSÃO DE DOMÍNIO!] {actor.Name} expandiu [{dName}] ({dTurns}t) — REGRA: {ruleDesc}!");
                return 0;
            }

            case EffectOp.CounterStance:
            {
                var cTurns = Math.Clamp(op.DurationTurns, 1, 4);
                actor.CounterStanceTurns = Math.Max(actor.CounterStanceTurns, cTurns);
                actor.CounterStanceMultiplier = Math.Clamp(op.Multiplier > 0 ? op.Multiplier : 1.25, 0.80, 2.80);
                actor.CounterStanceStat = op.ScalingStat;
                actor.CounterStanceElement = op.Element;
                battle.AddVisualEvent(actor.Id, actor.Id, "counter", cTurns, false, "CONTRA-POSTURA!", op.Element);
                RecordLog(battle, tickEvents, $"[POSTURA REATIVA] {actor.Name} preparou Contra-Golpe ({cTurns}t)!");
                return 0;
            }

            case EffectOp.MarkTarget:
            {
                var mTurns = Math.Clamp(op.DurationTurns, 2, 5);
                var mPot = Math.Clamp(op.Potency > 0 ? op.Potency : 0.30, 0.15, 0.50);
                target.MarkedRemainingTurns = Math.Max(target.MarkedRemainingTurns, mTurns);
                target.MarkedBonusDamage = Math.Max(target.MarkedBonusDamage, mPot);
                battle.AddVisualEvent(actor.Id, target.Id, "mark", (int)(mPot * 100), false, $"MARCADO +{(int)(mPot * 100)}%!", op.Element);
                RecordLog(battle, tickEvents, $"[MARCA!] {target.Name} foi marcado (+{(int)(mPot * 100)}% dano recebido por {mTurns}t)!");
                return 0;
            }

            case EffectOp.CloneStrike:
            {
                var hits = Math.Clamp(op.Count > 0 ? op.Count : 3, 2, 4);
                var total = 0;
                for (var h = 0; h < hits && target.IsAlive; h++)
                {
                    var hitOp = new EffectOperation
                    {
                        Op = EffectOp.Damage,
                        ScalingStat = op.ScalingStat,
                        Multiplier = Math.Clamp(op.Multiplier, 0.35, 2.20),
                        DamageType = op.DamageType,
                        Element = op.Element
                    };
                    total += ApplyDamageOperation(battle, actor, target, hitOp, rng, tickEvents, $"{skillName} #{h + 1}", skillFx ?? "slash", allowCounter: h == hits - 1);
                }
                return total;
            }

            case EffectOp.BloodPact:
            {
                var sacPct = Math.Clamp(op.Percent > 0 ? op.Percent : 0.14, 0.08, 0.25);
                var hpCost = Math.Max(1, (int)Math.Round(actor.MaxHp * sacPct));
                if (actor.Hp > hpCost + 1)
                {
                    actor.Hp -= hpCost;
                    battle.AddVisualEvent(actor.Id, actor.Id, "curse", hpCost, false, $"PACTO -{hpCost} HP", ElementType.Shadow);
                }
                var pactOp = new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = op.ScalingStat,
                    Multiplier = op.Multiplier * 1.25,
                    DamageType = op.DamageType,
                    Element = op.Element
                };
                return ApplyDamageOperation(battle, actor, target, pactOp, rng, tickEvents, $"Pacto: {skillName}", skillFx ?? "meteor");
            }

            case EffectOp.EquivalentExchange:
            {
                var purified = 0;
                for (var i = actor.Statuses.Count - 1; i >= 0 && purified < 2; i--)
                {
                    if (IsDebuff(actor.Statuses[i].Kind))
                    {
                        actor.Statuses.RemoveAt(i);
                        purified++;
                    }
                }
                var exchangeMult = 1.0 + (purified * 0.28) + (actor.ClassCharges * 0.08);
                var exOp = new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = op.ScalingStat,
                    Multiplier = op.Multiplier * exchangeMult,
                    DamageType = op.DamageType,
                    Element = op.Element
                };
                var dmg = ApplyDamageOperation(battle, actor, target, exOp, rng, tickEvents, purified > 0 ? $"Troca (+{purified}): {skillName}" : skillName, "domain");
                var selfHeal = Math.Max(6, (int)Math.Round(dmg * 0.22));
                actor.Hp = Math.Min(actor.MaxHp, actor.Hp + selfHeal);
                return dmg;
            }

            case EffectOp.ChainBounce:
            {
                var bounces = Math.Clamp(op.Count > 0 ? op.Count : 3, 2, 4);
                var enemySide = OppositeSide(actor.Side);
                var total = 0;
                var currentTarget = target;
                for (var b = 0; b < bounces; b++)
                {
                    var living = battle.Combatants.Where(c => c.Side == enemySide && c.IsAlive).ToList();
                    if (living.Count == 0)
                        break;
                    if (!currentTarget.IsAlive)
                        currentTarget = living[b % living.Count];

                    var decay = b == 0 ? 1.0 : Math.Max(0.70, 1.0 - (b * 0.08));
                    var bounceOp = new EffectOperation
                    {
                        Op = EffectOp.Damage,
                        ScalingStat = op.ScalingStat,
                        Multiplier = op.Multiplier * decay,
                        DamageType = op.DamageType,
                        Element = op.Element
                    };
                    total += ApplyDamageOperation(battle, actor, currentTarget, bounceOp, rng, tickEvents, $"{skillName} (Cadeia {b + 1})", skillFx ?? "lightning", allowCounter: b == 0);
                    currentTarget = living[(living.IndexOf(currentTarget) + 1) % living.Count];
                }
                return total;
            }

            case EffectOp.ManaBurn:
            {
                var burnAmt = Math.Clamp(op.Amount > 0 ? op.Amount : 16, 6, 70);
                var drained = Math.Min(target.Mp, burnAmt);
                target.Mp -= drained;
                var bonusScale = 1.0 + (drained * 0.015);
                var burnOp = new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = op.ScalingStat,
                    Multiplier = Math.Max(0.75, op.Multiplier) * bonusScale,
                    DamageType = DamageType.Magical,
                    Element = op.Element == ElementType.Physical ? ElementType.Arcane : op.Element
                };
                var dmg = ApplyDamageOperation(battle, actor, target, burnOp, rng, tickEvents, $"Queima de Mana (-{drained} MP)", "devour");
                if (drained > 0)
                {
                    var recover = Math.Max(3, drained / 2);
                    actor.Mp = Math.Min(actor.MaxMp, actor.Mp + recover);
                    RecordLog(battle, tickEvents, $"  -> {target.Name} perdeu -{drained} Mana; {actor.Name} absorveu +{recover} Mana!");
                }
                return dmg;
            }

            case EffectOp.ReflectShield:
            {
                var rTurns = Math.Clamp(op.DurationTurns, 2, 5);
                var rPct = Math.Clamp(op.Percent > 0 ? op.Percent : 0.35, 0.15, 0.60);
                target.ReflectShieldTurns = Math.Max(target.ReflectShieldTurns, rTurns);
                target.ReflectPercent = Math.Max(target.ReflectPercent, rPct);
                var shieldBonus = Math.Max(10, (int)Math.Round(GetEffectiveStat(actor, op.ScalingStat) * 1.1));
                target.ShieldHp += shieldBonus;
                battle.AddVisualEvent(actor.Id, target.Id, "counter", (int)(rPct * 100), false, $"ESPELHO {(int)(rPct * 100)}%!", op.Element);
                RecordLog(battle, tickEvents, $"[ESCUDO REFLETOR] {target.Name} reflete {(int)(rPct * 100)}% do dano e ganhou +{shieldBonus} Escudo ({rTurns}t)!");
                return 0;
            }

            case EffectOp.ArmorBreak:
            {
                var abTurns = Math.Clamp(op.DurationTurns, 2, 5);
                var abPct = Math.Clamp(op.Percent > 0 ? op.Percent : 0.30, 0.15, 0.45);
                target.ArmorBrokenTurns = Math.Max(target.ArmorBrokenTurns, abTurns);
                target.ArmorBreakPercent = Math.Max(target.ArmorBreakPercent, abPct);
                battle.AddVisualEvent(actor.Id, target.Id, "mark", (int)(abPct * 100), false, $"QUEBRA -{(int)(abPct * 100)}% DEF!", op.Element);
                RecordLog(battle, tickEvents, $"[QUEBRA-ARMADURA] Defesas de {target.Name} reduzidas em -{(int)(abPct * 100)}% ({abTurns}t)!");
                if (op.Multiplier > 0.35)
                {
                    return ApplyDamageOperation(battle, actor, target, new EffectOperation
                    {
                        Op = EffectOp.Damage,
                        ScalingStat = op.ScalingStat,
                        Multiplier = op.Multiplier,
                        DamageType = op.DamageType,
                        Element = op.Element
                    }, rng, tickEvents, skillName, "slash");
                }
                return 0;
            }

            case EffectOp.StatusDetonate:
            {
                var dotStatuses = target.Statuses.Where(s => s.Kind is StatusEffectKind.Burn or StatusEffectKind.Poison && s.RemainingTurns > 0).ToList();
                var dotStacks = dotStatuses.Sum(s => s.RemainingTurns);
                foreach (var st in dotStatuses)
                {
                    target.Statuses.Remove(st);
                }
                var detMult = Math.Max(0.85, op.Multiplier) * (1.0 + Math.Min(2.0, dotStacks * 0.35));
                var detOp = new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = op.ScalingStat,
                    Multiplier = detMult,
                    DamageType = op.DamageType,
                    Element = op.Element == ElementType.Physical ? ElementType.Fire : op.Element
                };
                var label = dotStacks > 0 ? $"DETONAÇÃO ({dotStacks}x): {skillName}" : skillName;
                return ApplyDamageOperation(battle, actor, target, detOp, rng, tickEvents, label, dotStacks > 0 ? "meteor" : "fire");
            }

            case EffectOp.TimeRewind:
            {
                var missingHp = Math.Max(0, target.MaxHp - target.Hp);
                var pct = Math.Clamp(op.Percent > 0 ? op.Percent : 0.35, 0.15, 0.55);
                var heal = Math.Max(14, (int)Math.Round(missingHp * pct) + (actor.Level * 3));
                var before = target.Hp;
                target.Hp = Math.Min(target.MaxHp, target.Hp + heal);
                var gained = target.Hp - before;

                // Purifica 1 debuff ao retroceder o tempo!
                var debuff = target.Statuses.FirstOrDefault(s => IsDebuff(s.Kind));
                if (debuff is not null)
                    target.Statuses.Remove(debuff);

                target.Atb = Math.Min(StatsCalculator.AtbMax, target.Atb + 160);
                battle.AddVisualEvent(actor.Id, target.Id, "chrono", gained, true, $"REBOBINAR +{gained}!", ElementType.Arcane);
                RecordLog(battle, tickEvents, $"[REBOBINAR TEMPO] {target.Name} recuperou +{gained} Vida, purificou efeito e ganhou +160 BTA!");
                return 0;
            }

            case EffectOp.SoulLink:
            {
                var statVal = GetEffectiveStat(actor, op.ScalingStat);
                var amount = Math.Max(14, (int)Math.Round((statVal * 2.0 + actor.Level * 3) * Math.Max(0.65, op.Multiplier)));
                var livingAllies = battle.Combatants.Where(c => c.Side == actor.Side && c.IsAlive).ToList();
                var avgRatio = livingAllies.Count > 0
                    ? livingAllies.Average(c => (double)c.Hp / Math.Max(1, c.MaxHp))
                    : 1.0;

                foreach (var ally in livingAllies)
                {
                    var equalizedHp = Math.Max(ally.Hp, (int)Math.Round(ally.MaxHp * avgRatio));
                    var newHp = Math.Min(ally.MaxHp, equalizedHp + amount);
                    var gained = Math.Max(0, newHp - ally.Hp);
                    ally.Hp = newHp;
                    ally.ShieldHp += Math.Max(8, amount / 2);
                    battle.AddVisualEvent(actor.Id, ally.Id, "heal", gained, false, $"ELO +{gained}!", ElementType.Holy);
                }
                RecordLog(battle, tickEvents, $"[ELO ESPIRITUAL] {actor.Name} equalizou a Vida da equipe (+{amount} cura e Escudo)!");
                return 0;
            }

            case EffectOp.GravityCrush:
            {
                var pct = Math.Clamp(op.Percent > 0 ? op.Percent : 0.16, 0.08, 0.25);
                var effectivePct = target.IsRaidBoss ? Math.Min(0.06, pct * 0.40) : pct;
                var gravDmg = Math.Max(10, (int)Math.Round(target.Hp * effectivePct));
                target.Hp = Math.Max(1, target.Hp - gravDmg);
                target.Atb = Math.Max(0, target.Atb - 180);
                actor.Threat += gravDmg;
                battle.AddVisualEvent(actor.Id, target.Id, "domain", gravDmg, true, $"GRAVIDADE -{gravDmg}!", ElementType.Shadow);
                RecordLog(battle, tickEvents, $"[COLAPSO GRAVITACIONAL] {target.Name} sofreu -{gravDmg} e teve BTA atrasado (-180)!");
                TryInterruptActiveTelegraph(battle, actor, target, tickEvents);
                return gravDmg;
            }

            case EffectOp.Overdrive:
            {
                var pct = Math.Clamp(op.Percent > 0 ? op.Percent : 0.25, 0.12, 0.45);
                var turns = Math.Clamp(op.DurationTurns, 2, 4);
                ApplyOrRefreshStatus(target, new ActiveStatusEffect
                {
                    Kind = StatusEffectKind.Haste,
                    RemainingTurns = turns,
                    Potency = 0.40
                });
                target.Statuses.Add(new ActiveStatusEffect
                {
                    Kind = StatusEffectKind.Haste,
                    RemainingTurns = turns,
                    Potency = pct,
                    ModStat = op.ScalingStat,
                    StatPercent = pct
                });
                target.Atb = Math.Min(StatsCalculator.AtbMax, target.Atb + 260);
                battle.AddVisualEvent(actor.Id, target.Id, "chrono", (int)(pct * 100), true, $"SOBRECARGA +{(int)(pct * 100)}%!", op.Element);
                RecordLog(battle, tickEvents, $"[SOBRECARGA!] {target.Name} acelerou (+{(int)(pct * 100)}% {PtBrLabels.FormatStat(op.ScalingStat)}, Aceleração e +260 BTA)!");
                return 0;
            }

            case EffectOp.CaptureMonster:
            {
                var mode = op.CaptureMode == CaptureMode.None ? CaptureMode.Beast : op.CaptureMode;
                if (target.IsPlayer || target.IsSummon || target.IsRaidBoss)
                {
                    RecordLog(battle, tickEvents, $"  -> Não é possível {(mode == CaptureMode.Shadow ? "extrair sombra de" : "capturar")} {target.Name}!");
                    return 0;
                }

                // Marca o inimigo para captura/extração automática ao ser derrotado nesta batalha!
                target.CaptureMarkMode = mode;
                target.CaptureMarkOwnerId = actor.Id;

                var hpRatio = target.MaxHp > 0 ? (double)target.Hp / target.MaxHp : 1.0;
                var threshold = Math.Clamp(op.Percent > 0 ? op.Percent : 0.35, 0.15, 0.65);
                var chance = Math.Clamp(op.Chance > 0 ? op.Chance : 0.80, 0.25, 1.0);

                if (hpRatio <= threshold && rng.NextDouble() <= chance)
                {
                    target.Hp = 0;
                    var comp = RegisterCapturedCompanion(battle, actor, target, mode, op.Element);
                    var verb = mode == CaptureMode.Shadow ? "ERGAM-SE! Sombra extraída" : "CAPTURADO!";
                    battle.AddVisualEvent(actor.Id, target.Id, "capture", target.Level, true, $"{verb}: {comp.Name}!", op.Element);
                    RecordLog(battle, tickEvents, $"[{(mode == CaptureMode.Shadow ? "EXTRAÇÃO DE SOMBRA" : "CAPTURA REAL")}!] {actor.Name} {(mode == CaptureMode.Shadow ? "ergueu a sombra de" : "capturou")} [{comp.Name}] (Nv.{comp.Level}) para sua equipe permanente!");
                    return 0;
                }

                var markVerb = mode == CaptureMode.Shadow ? "marcou a sombra de" : "lançou Orbe de Captura em";
                battle.AddVisualEvent(actor.Id, target.Id, "capture", 0, false, mode == CaptureMode.Shadow ? "SOMBRA MARCADA!" : "ORBE MARCADO!", op.Element);
                RecordLog(battle, tickEvents, $"  -> {actor.Name} {markVerb} {target.Name} (enfraqueça abaixo de {(int)(threshold * 100)}% HP ou derrote para garantir!).");
                return 0;
            }

            case EffectOp.SummonCaptured:
            {
                var mode = op.CaptureMode == CaptureMode.None ? CaptureMode.Beast : op.CaptureMode;
                var roster = actor.CapturedCompanions
                    .Where(c => c.Mode == mode)
                    .ToList();
                if (roster.Count == 0 && actor.CapturedCompanions.Count > 0)
                    roster = actor.CapturedCompanions.ToList();

                string summonName;
                char summonGlyph = '&';
                var summonElem = op.Element;
                var sigAttackName = mode == CaptureMode.Shadow ? "Corte Sombrio" : "Investida Feral";
                var levelBonusMult = 1.0;

                if (roster.Count > 0)
                {
                    var picked = roster[actor.NextCapturedSummonIndex % roster.Count];
                    actor.NextCapturedSummonIndex++;
                    summonName = mode == CaptureMode.Shadow ? $"Sombra: {picked.Name}" : $"{picked.Name} [Equipe]";
                    summonGlyph = picked.Glyph;
                    summonElem = picked.Element;
                    sigAttackName = string.IsNullOrWhiteSpace(picked.SignatureSkillName) ? sigAttackName : picked.SignatureSkillName;
                    levelBonusMult = 1.15;
                }
                else
                {
                    summonName = string.IsNullOrWhiteSpace(op.SummonName)
                        ? (mode == CaptureMode.Shadow ? "Cavaleiro Sombrio" : "Lobo das Brasas")
                        : op.SummonName;
                }

                var turns = Math.Clamp(op.DurationTurns, 3, 6);
                var existingSummons = battle.Combatants
                    .Where(c => c.IsSummon && c.OwnerId == actor.Id && c.IsAlive)
                    .ToList();

                if (existingSummons.Count >= 2)
                {
                    var refreshed = existingSummons[0];
                    refreshed.SummonRemainingTurns = Math.Max(refreshed.SummonRemainingTurns, turns);
                    refreshed.Hp = refreshed.MaxHp;
                    refreshed.Atb = Math.Min(StatsCalculator.AtbMax, refreshed.Atb + 400);
                    battle.AddVisualEvent(actor.Id, refreshed.Id, "summon", refreshed.MaxHp, true, $"EVOLUIU {refreshed.Name}!", summonElem);
                    RecordLog(battle, tickEvents, $"[EQUIPE!] {actor.Name} revigorou [{refreshed.Name}] ({turns} turnos)!");
                    return 0;
                }

                var mult = Math.Clamp(op.Multiplier * levelBonusMult, 0.55, 2.35);
                var sStats = new PrimaryStats(
                    Math.Max(5, (int)Math.Round(actor.Stats.Str * mult)),
                    Math.Max(5, (int)Math.Round(actor.Stats.Vit * mult)),
                    Math.Max(5, (int)Math.Round(actor.Stats.Mag * mult)),
                    Math.Max(5, (int)Math.Round(actor.Stats.Spr * mult)),
                    Math.Max(7, (int)Math.Round(actor.Stats.Dex * Math.Max(0.90, mult))),
                    Math.Max(5, actor.Stats.Lck));
                var sDerived = StatsCalculator.CalculateDerived(actor.Level, sStats);

                var summon = new CombatantState
                {
                    Id = $"cap_{actor.Id}_{battle.Tick}_{existingSummons.Count + 1}",
                    Name = summonName,
                    Glyph = summonGlyph,
                    IsPlayer = false,
                    IsNpcAlly = true,
                    IsSummon = true,
                    OwnerId = actor.Id,
                    SummonRemainingTurns = turns,
                    Side = actor.Side,
                    Level = actor.Level,
                    Stats = sStats,
                    Derived = sDerived,
                    Hp = Math.Max(30, (int)Math.Round(sDerived.MaxHp * 0.72)),
                    MaxHp = Math.Max(30, (int)Math.Round(sDerived.MaxHp * 0.72)),
                    Mp = Math.Max(24, sDerived.MaxMp),
                    MaxMp = Math.Max(24, sDerived.MaxMp),
                    Atb = StatsCalculator.AtbMax * 0.65
                };

                summon.Skills.Add(new SkillDefinition
                {
                    Id = $"{summon.Id}_sig",
                    Name = sigAttackName,
                    Description = "Técnica exclusiva do companheiro invocado.",
                    Kind = SkillKind.Active,
                    Target = SkillTarget.SingleEnemy,
                    Element = summonElem,
                    MpCost = 4,
                    VisualFx = summonElem == ElementType.Lightning ? "lightning" : (summonElem == ElementType.Fire ? "fire" : "slash"),
                    Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = op.ScalingStat, Multiplier = Math.Clamp(1.12 * mult, 0.90, 2.35), DamageType = op.DamageType, Element = summonElem }]
                });

                battle.Combatants.Add(summon);
                var summonTag = roster.Count > 0 ? (mode == CaptureMode.Shadow ? "EXÉRCITO SOMBRIO" : "COMPANHEIRO CAPTURADO") : "INVOCAÇÃO";
                battle.AddVisualEvent(actor.Id, summon.Id, "summon", summon.MaxHp, true, $"{summonTag}: {summonName}!", summonElem);
                RecordLog(battle, tickEvents, $"[{summonTag}!] {actor.Name} chamou [{summonName}] para a batalha ({turns} turnos)!");
                return 0;
            }

            case EffectOp.DivineIntervention:
            {
                var deity = string.IsNullOrWhiteSpace(op.DeityName) ? "Divindade do Panteão" : op.DeityName;
                var mult = Math.Clamp(op.Multiplier > 0 ? op.Multiplier : 1.25, 0.60, 3.20);
                var allies = battle.Combatants.Where(c => c.Side == actor.Side && c.IsAlive).ToList();
                var enemies = battle.Combatants.Where(c => c.Side != actor.Side && c.IsAlive).ToList();
                var dealt = 0;

                battle.AddVisualEvent(actor.Id, actor.Id, "divine", 0, true, $"DEUS: {deity.ToUpperInvariant()}!", op.Element);
                RecordLog(battle, tickEvents, $"[INTERVENÇÃO DIVINA!] {actor.Name} clamou por [{deity}] — o céu se abriu sobre a arena!");

                switch (op.DeityAspect)
                {
                    case DeityAspect.Sun:
                    {
                        foreach (var en in enemies)
                        {
                            dealt += ApplyDamageOperation(battle, actor, en, new EffectOperation
                            {
                                Op = EffectOp.Damage, ScalingStat = op.ScalingStat, Multiplier = mult * 0.92, DamageType = DamageType.Magical, Element = ElementType.Holy
                            }, rng, tickEvents, deity, "fire", allowCounter: false);
                            if (en.IsAlive)
                                ApplyOrRefreshStatus(en, new ActiveStatusEffect { Kind = StatusEffectKind.Burn, RemainingTurns = 3, Potency = 0.14 });
                        }
                        foreach (var al in allies)
                        {
                            var deb = al.Statuses.FirstOrDefault(s => IsDebuff(s.Kind));
                            if (deb is not null) al.Statuses.Remove(deb);
                        }
                        RecordLog(battle, tickEvents, $"  -> [{deity}] incinerou os inimigos com luz solar e purificou o grupo!");
                        return dealt;
                    }

                    case DeityAspect.Mercy:
                    {
                        // Ressuscita até 1 aliado caído!
                        var fallen = battle.Combatants.FirstOrDefault(c => c.Side == actor.Side && !c.IsSummon && !c.IsAlive);
                        if (fallen is not null)
                        {
                            fallen.Hp = Math.Max(15, (int)Math.Round(fallen.MaxHp * 0.40));
                            fallen.Atb = 300;
                            battle.AddVisualEvent(actor.Id, fallen.Id, "divine", fallen.Hp, true, $"RESSUSCITOU +{fallen.Hp}!", ElementType.Holy);
                            RecordLog(battle, tickEvents, $"  -> [{deity}] realizou um MILAGRE e ressuscitou {fallen.Name} com {fallen.Hp} HP!");
                            allies = battle.Combatants.Where(c => c.Side == actor.Side && c.IsAlive).ToList();
                        }

                        var statVal = GetEffectiveStat(actor, op.ScalingStat);
                        var healAmt = Math.Max(18, (int)Math.Round((statVal * 2.1 + actor.Level * 4) * mult));
                        foreach (var al in allies)
                        {
                            var before = al.Hp;
                            al.Hp = Math.Min(al.MaxHp, al.Hp + healAmt);
                            ApplyOrRefreshStatus(al, new ActiveStatusEffect { Kind = StatusEffectKind.Regen, RemainingTurns = 3, Potency = 0.10 });
                            battle.AddVisualEvent(actor.Id, al.Id, "heal", al.Hp - before, true, $"+{al.Hp - before} GRAÇA", ElementType.Holy);
                        }
                        RecordLog(battle, tickEvents, $"  -> [{deity}] derramou bênção curativa (+{healAmt} HP + Regeneração) em todos os aliados!");
                        return 0;
                    }

                    case DeityAspect.Storm:
                    {
                        for (var h = 0; h < 3 && enemies.Any(e => e.IsAlive); h++)
                        {
                            var aliveE = enemies.Where(e => e.IsAlive).ToList();
                            var pick = aliveE[h % aliveE.Count];
                            dealt += ApplyDamageOperation(battle, actor, pick, new EffectOperation
                            {
                                Op = EffectOp.Damage, ScalingStat = op.ScalingStat, Multiplier = mult * 0.65, DamageType = DamageType.Magical, Element = ElementType.Lightning
                            }, rng, tickEvents, deity, "lightning", allowCounter: false);
                            if (pick.IsAlive && rng.NextDouble() < 0.40)
                                ApplyOrRefreshStatus(pick, new ActiveStatusEffect { Kind = StatusEffectKind.Stun, RemainingTurns = 1, Potency = 1.0 });
                        }
                        foreach (var al in allies)
                        {
                            ApplyOrRefreshStatus(al, new ActiveStatusEffect { Kind = StatusEffectKind.Haste, RemainingTurns = 3, Potency = 0.40 });
                            al.Atb = Math.Min(StatsCalculator.AtbMax, al.Atb + 160);
                        }
                        RecordLog(battle, tickEvents, $"  -> [{deity}] fustigou os inimigos com trovões e acelerou toda a equipe!");
                        return dealt;
                    }

                    case DeityAspect.Aegis:
                    {
                        var statVal = GetEffectiveStat(actor, op.ScalingStat);
                        var sh = Math.Max(20, (int)Math.Round((statVal * 2.2 + actor.Level * 5) * mult));
                        foreach (var al in allies)
                        {
                            al.ShieldHp += sh;
                            al.ReflectShieldTurns = Math.Max(al.ReflectShieldTurns, 2);
                            al.ReflectPercent = Math.Max(al.ReflectPercent, 0.32);
                            ApplyOrRefreshStatus(al, new ActiveStatusEffect { Kind = StatusEffectKind.Barrier, RemainingTurns = 3, Potency = 0.35 });
                            ApplyOrRefreshStatus(al, new ActiveStatusEffect { Kind = StatusEffectKind.MBarrier, RemainingTurns = 3, Potency = 0.35 });
                            battle.AddVisualEvent(actor.Id, al.Id, "shield", sh, true, $"ÉGIDE +{sh}!", ElementType.Holy);
                        }
                        RecordLog(battle, tickEvents, $"  -> [{deity}] envolveu toda a equipe em Escudo (+{sh}), Barreiras e Reflexão!");
                        return 0;
                    }

                    case DeityAspect.Eclipse:
                    {
                        foreach (var en in enemies)
                        {
                            var buffs = en.Statuses.Where(s => !IsDebuff(s.Kind)).Take(2).ToList();
                            foreach (var b in buffs) en.Statuses.Remove(b);
                            ApplyOrRefreshStatus(en, new ActiveStatusEffect { Kind = StatusEffectKind.Silence, RemainingTurns = 2, Potency = 1.0 });
                            en.ArmorBrokenTurns = Math.Max(en.ArmorBrokenTurns, 3);
                            en.ArmorBreakPercent = Math.Max(en.ArmorBreakPercent, 0.32);
                            var gDmg = Math.Max(10, (int)Math.Round(en.Hp * (en.IsRaidBoss ? 0.06 : 0.14)));
                            en.Hp = Math.Max(1, en.Hp - gDmg);
                            dealt += gDmg;
                            battle.AddVisualEvent(actor.Id, en.Id, "domain", gDmg, true, $"SELADO -{gDmg}", ElementType.Shadow);
                        }
                        RecordLog(battle, tickEvents, $"  -> [{deity}] dissipou proteções, silenciou e quebrou as armaduras inimigas!");
                        return dealt;
                    }

                    default: // War
                    {
                        foreach (var al in allies)
                        {
                            ApplyOrRefreshStatus(al, new ActiveStatusEffect { Kind = StatusEffectKind.Haste, RemainingTurns = 3, Potency = 0.35, ModStat = StatKind.Str, StatPercent = 0.28 });
                            al.Atb = Math.Min(StatsCalculator.AtbMax, al.Atb + 200);
                        }
                        foreach (var en in enemies)
                        {
                            dealt += ApplyDamageOperation(battle, actor, en, new EffectOperation
                            {
                                Op = EffectOp.Damage, ScalingStat = op.ScalingStat, Multiplier = mult * 0.78, DamageType = DamageType.Physical, Element = ElementType.Fire
                            }, rng, tickEvents, deity, "fire", allowCounter: false);
                        }
                        RecordLog(battle, tickEvents, $"  -> [{deity}] inflamou a equipe em Fúria de Guerra (+28% FOR + Aceleração)!");
                        return dealt;
                    }
                }
            }

            case EffectOp.SetTrap:
            {
                var trapName = string.IsNullOrWhiteSpace(op.TrapName) ? "Armadilha Oculta" : op.TrapName;
                var ownTraps = battle.ActiveTraps.Where(t => t.OwnerId == actor.Id).ToList();
                if (ownTraps.Count >= 2)
                    battle.ActiveTraps.Remove(ownTraps[0]);

                battle.ActiveTraps.Add(new ActiveTrapState
                {
                    Name = trapName,
                    Kind = op.TrapKind,
                    OwnerId = actor.Id,
                    OwnerSide = actor.Side,
                    ScalingStat = op.ScalingStat,
                    Multiplier = Math.Clamp(op.Multiplier > 0 ? op.Multiplier : 1.25, 0.70, 3.0),
                    Element = op.Element,
                    RemainingTurns = Math.Clamp(op.DurationTurns, 2, 5)
                });
                battle.AddVisualEvent(actor.Id, actor.Id, "trap", 0, false, $"ARMADILHA: {trapName}!", op.Element);
                RecordLog(battle, tickEvents, $"[ARMADILHA OCULTA] {actor.Name} posicionou [{trapName}] ({PtBrLabels.FormatTrapKind(op.TrapKind)})!");
                return 0;
            }

            case EffectOp.DomainBreak:
            {
                var broke = false;
                if (battle.ActiveDomain is { RemainingTurns: > 0 } dom)
                {
                    var oldName = dom.Name;
                    battle.ActiveDomain = null;
                    broke = true;
                    battle.AddVisualEvent(actor.Id, actor.Id, "anomaly", 0, true, $"ESTILHAÇOU: {oldName.ToUpperInvariant()}!", op.Element);
                    RecordLog(battle, tickEvents, $"[RUPTURA DE DOMÍNIO!] {actor.Name} estilhaçou completamente [{oldName}]!");
                }
                else
                {
                    var buff = target.Statuses.FirstOrDefault(s => !IsDebuff(s.Kind));
                    if (buff is not null) target.Statuses.Remove(buff);
                }

                var mult = broke ? op.Multiplier * 1.50 : op.Multiplier;
                return ApplyDamageOperation(battle, actor, target, new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = op.ScalingStat,
                    Multiplier = mult,
                    DamageType = op.DamageType,
                    Element = op.Element
                }, rng, tickEvents, broke ? $"Ruptura: {skillName}" : skillName, "anomaly");
            }

            case EffectOp.DelayedJudgment:
            {
                var sealName = string.IsNullOrWhiteSpace(op.SealName) ? "Sentença Retardada" : op.SealName;
                var turns = Math.Clamp(op.DurationTurns, 2, 4);
                var recPct = Math.Clamp(op.Percent > 0 ? op.Percent : 0.65, 0.35, 1.0);
                var statVal = GetEffectiveStat(actor, op.ScalingStat);
                var baseBonus = Math.Max(15, (int)Math.Round((statVal * 1.6 + actor.Level * 3) * Math.Max(0.5, op.Multiplier)));

                target.DelayedSeal = new ActiveDelayedSeal
                {
                    Name = sealName,
                    OwnerId = actor.Id,
                    RemainingTurns = turns,
                    RecordPercent = recPct,
                    RecordedDamage = 0,
                    BaseBonusDamage = baseBonus,
                    Element = op.Element
                };
                battle.AddVisualEvent(actor.Id, target.Id, "mark", turns, true, $"SELO {turns}t: {sealName.ToUpperInvariant()}!", op.Element);
                RecordLog(battle, tickEvents, $"[SENTENÇA RETARDADA!] {actor.Name} selou {target.Name} com [{sealName}] ({turns}t): grava {(int)(recPct * 100)}% de TODO dano aliado (1.5x se Marcado) e detona ignorando escudos!");
                return 0;
            }

            case EffectOp.BindingVow:
            {
                var turns = Math.Clamp(op.DurationTurns, 2, 5);
                actor.ActiveVow = op.VowKind;
                actor.BindingVowTurns = turns;

                if (op.VowKind == BindingVowKind.MartyrShield)
                {
                    var sac = Math.Max(1, (int)Math.Round(actor.MaxHp * 0.20));
                    if (actor.Hp > sac + 1) actor.Hp -= sac;
                    var sh = Math.Max(30, (int)Math.Round(actor.MaxHp * 0.45));
                    actor.ShieldHp += sh;
                    actor.ReflectShieldTurns = Math.Max(actor.ReflectShieldTurns, turns);
                    actor.ReflectPercent = Math.Max(actor.ReflectPercent, 0.45);
                    actor.CounterStanceTurns = Math.Max(actor.CounterStanceTurns, turns);
                    actor.CounterStanceMultiplier = Math.Max(actor.CounterStanceMultiplier, 1.35);
                }
                else if (op.VowKind == BindingVowKind.AbsoluteExecution)
                {
                    var sac = Math.Max(1, (int)Math.Round(actor.MaxHp * 0.22));
                    if (actor.Hp > sac + 1) actor.Hp -= sac;
                }

                battle.AddVisualEvent(actor.Id, actor.Id, "transform", turns, true, $"VOTO ({turns}t): {PtBrLabels.FormatBindingVow(op.VowKind)}", op.Element);
                RecordLog(battle, tickEvents, $"[VOTO VINCULATIVO!] {actor.Name} firmou contrato ({turns}t): {PtBrLabels.FormatBindingVow(op.VowKind)}!");
                return 0;
            }

            case EffectOp.AdaptiveWheel:
            {
                var turns = Math.Clamp(op.DurationTurns, 3, 6);
                var red = Math.Clamp(op.Percent > 0 ? op.Percent : 0.45, 0.25, 0.60);
                actor.AdaptiveWheelTurns = Math.Max(actor.AdaptiveWheelTurns, turns);
                actor.AdaptiveDamageReduction = Math.Max(actor.AdaptiveDamageReduction, red);
                battle.AddVisualEvent(actor.Id, actor.Id, "domain", turns, true, $"RODA DA ADAPTAÇÃO ({turns}t)!", op.Element);
                RecordLog(battle, tickEvents, $"[RODA DA ADAPTAÇÃO!] {actor.Name} invocou a Roda ({turns}t): cada elemento recebido gira a Roda (-{(int)(red * 100)}% dano futuro, +12% cura e +30% revide)!");
                return 0;
            }

            case EffectOp.FateSwap:
            {
                // 1. Transfere debuffs do conjurador para o alvo inimigo
                var myDebuffs = actor.Statuses.Where(s => IsDebuff(s.Kind)).ToList();
                var transferred = 0;
                foreach (var deb in myDebuffs)
                {
                    actor.Statuses.Remove(deb);
                    ApplyOrRefreshStatus(target, new ActiveStatusEffect { Kind = deb.Kind, RemainingTurns = Math.Max(2, deb.RemainingTurns), Potency = deb.Potency });
                    transferred++;
                }

                // 2. Rouba até 2 buffs do inimigo para o conjurador
                var enemyBuffs = target.Statuses.Where(s => !IsDebuff(s.Kind)).Take(2).ToList();
                var stolenBuffs = 0;
                foreach (var buf in enemyBuffs)
                {
                    target.Statuses.Remove(buf);
                    ApplyOrRefreshStatus(actor, new ActiveStatusEffect { Kind = buf.Kind, RemainingTurns = Math.Max(2, buf.RemainingTurns), Potency = buf.Potency, ModStat = buf.ModStat, StatPercent = buf.StatPercent });
                    stolenBuffs++;
                }

                // 3. Se conjurador estiver com % de HP menor que o alvo, drena parte da diferença!
                var dealt = 0;
                var actorPct = (double)actor.Hp / Math.Max(1, actor.MaxHp);
                var targetPct = (double)target.Hp / Math.Max(1, target.MaxHp);
                if (targetPct > actorPct)
                {
                    var gap = Math.Min(0.40, (targetPct - actorPct) * Math.Clamp(op.Percent > 0 ? op.Percent : 0.45, 0.25, 0.65));
                    var drainDmg = Math.Max(12, (int)Math.Round(target.MaxHp * (target.IsRaidBoss ? gap * 0.25 : gap)));
                    target.Hp = Math.Max(1, target.Hp - drainDmg);
                    var healGain = Math.Max(12, (int)Math.Round(actor.MaxHp * gap));
                    if (!(actor.BindingVowTurns > 0 && actor.ActiveVow == BindingVowKind.NoHealDoublePower))
                        actor.Hp = Math.Min(actor.MaxHp, actor.Hp + healGain);
                    dealt += drainDmg;
                }

                // 4. Inverte barras BTA se o alvo estiver mais adiantado!
                if (target.Atb > actor.Atb)
                {
                    var tmpAtb = actor.Atb;
                    actor.Atb = Math.Min(StatsCalculator.AtbMax - 50, target.Atb);
                    target.Atb = tmpAtb;
                }

                battle.AddVisualEvent(actor.Id, target.Id, "anomaly", dealt, true, "INVERSÃO CAUSAL!", op.Element);
                RecordLog(battle, tickEvents, $"[INVERSÃO CAUSAL!] {actor.Name} inverteu o destino com {target.Name} ({transferred} debuffs transferidos, {stolenBuffs} buffs roubados, -{dealt} HP)!");
                return dealt;
            }

            case EffectOp.EchoLoop:
            {
                var stacks = Math.Clamp(op.DurationTurns, 1, 3);
                var pot = Math.Clamp(op.Percent > 0 ? op.Percent : 0.65, 0.45, 0.85);
                actor.EchoLoopTurns = Math.Max(actor.EchoLoopTurns, stacks);
                actor.EchoPotency = Math.Max(actor.EchoPotency, pot);
                battle.AddVisualEvent(actor.Id, actor.Id, "chrono", (int)(pot * 100), true, $"ECO PRONTO x{stacks} ({(int)(pot * 100)}%)!", op.Element);
                RecordLog(battle, tickEvents, $"[ESPIRAL DE ECO!] {actor.Name} preparou {stacks} Eco(s) Recursivo(s): as próximas habilidades ativas repetirão automaticamente com {(int)(pot * 100)}% poder e 0 MP!");
                return 0;
            }

            case EffectOp.PhaseShiftRule:
            {
                var dom = battle.ActiveDomain is { RemainingTurns: > 0 } curDom ? curDom : null;
                var enemies = battle.Combatants.Where(c => c.Side != actor.Side && c.IsAlive).ToList();
                var allies = battle.Combatants.Where(c => c.Side == actor.Side && c.IsAlive).ToList();
                var dealt = 0;

                if (dom is not null && dom.OwnerSide != actor.Side)
                {
                    // RAMO A: ROUBA / INVERTE A POSSE DO DOMÍNIO INIMIGO PARA O SEU LADO!
                    dom.OwnerId = actor.Id;
                    dom.OwnerSide = actor.Side;
                    dom.RemainingTurns = Math.Min(6, dom.RemainingTurns + 2);
                    battle.AddVisualEvent(actor.Id, actor.Id, "anomaly", dom.RemainingTurns, true, $"DOMÍNIO ROUBADO: {dom.Name.ToUpperInvariant()}!", op.Element);
                    RecordLog(battle, tickEvents, $"[PARADOXO: USURPAÇÃO!] {actor.Name} INVERTEU a posse do domínio inimigo [{dom.Name}] para o próprio lado (+2t)!");
                    foreach (var en in enemies)
                    {
                        dealt += ApplyDamageOperation(battle, actor, en, new EffectOperation
                        {
                            Op = EffectOp.Damage, ScalingStat = op.ScalingStat, Multiplier = op.Multiplier * 1.15, DamageType = op.DamageType, Element = op.Element
                        }, rng, tickEvents, "Usurpação de Domínio", "anomaly", allowCounter: false);
                    }
                    return dealt;
                }

                if (dom is not null && dom.OwnerSide == actor.Side)
                {
                    // RAMO B: COM DOMÍNIO ALIADO ATIVO -> RESSONÂNCIA DE 1.65x DANO + PARALISIA + +2t DOMÍNIO!
                    dom.RemainingTurns = Math.Min(6, dom.RemainingTurns + 2);
                    battle.AddVisualEvent(actor.Id, actor.Id, "domain", dom.RemainingTurns, true, $"RESSONÂNCIA DE DOMÍNIO +2t!", op.Element);
                    RecordLog(battle, tickEvents, $"[PARADOXO: RESSONÂNCIA!] Dentro de [{dom.Name}], {actor.Name} amplificou o golpe em 1.65x e estendeu o domínio (+2t)!");
                    foreach (var en in enemies)
                    {
                        dealt += ApplyDamageOperation(battle, actor, en, new EffectOperation
                        {
                            Op = EffectOp.Damage, ScalingStat = op.ScalingStat, Multiplier = op.Multiplier * 1.65, DamageType = op.DamageType, Element = op.Element
                        }, rng, tickEvents, "Paradoxo de Ressonância", "domain", allowCounter: false);
                        if (en.IsAlive)
                            ApplyOrRefreshStatus(en, new ActiveStatusEffect { Kind = StatusEffectKind.Stop, RemainingTurns = 1, Potency = 1.0 });
                    }
                    return dealt;
                }

                // RAMO C: SEM DOMÍNIO -> CONVERTE TODAS AS CARGAS EM ESCUDO COLETIVO + COLAPSO GRAVITACIONAL!
                var spent = actor.ClassCharges;
                actor.ClassCharges = 0;
                var shAmt = Math.Max(24, (int)Math.Round(actor.MaxHp * (0.18 + spent * 0.08)));
                foreach (var al in allies)
                {
                    al.ShieldHp += shAmt;
                    battle.AddVisualEvent(actor.Id, al.Id, "shield", shAmt, false, $"PARADOXO +{shAmt}!", op.Element);
                }
                foreach (var en in enemies)
                {
                    var gPct = Math.Clamp(0.14 + (spent * 0.03), 0.14, 0.25);
                    var gDmg = Math.Max(12, (int)Math.Round(en.Hp * (en.IsRaidBoss ? gPct * 0.35 : gPct)));
                    en.Hp = Math.Max(1, en.Hp - gDmg);
                    dealt += gDmg;
                    battle.AddVisualEvent(actor.Id, en.Id, "domain", gDmg, true, $"PARADOXO -{gDmg}!", op.Element);
                }
                RecordLog(battle, tickEvents, $"[PARADOXO: EQUILÍBRIO!] Sem domínio ativo, {actor.Name} converteu {spent} carga(s) em Escudo (+{shAmt}) para aliados e Gravidade nos inimigos!");
                return dealt;
            }

            default:
                return ExecuteOperationV6(battle, actor, target, op, accumulatedDamage, rng, tickEvents, skillName, skillFx);
        }
    }

    private static CapturedCompanion RegisterCapturedCompanion(
        BattleState battle,
        CombatantState owner,
        CombatantState target,
        CaptureMode mode,
        ElementType fallbackElement)
    {
        var firstSkill = target.Skills.FirstOrDefault(s => s.Kind == SkillKind.Active);
        var comp = new CapturedCompanion
        {
            Id = $"comp_{target.Id}_{battle.Tick}",
            Name = target.Name,
            Glyph = target.Glyph,
            Level = target.Level,
            Element = firstSkill?.Element ?? fallbackElement,
            Mode = mode,
            SignatureSkillName = firstSkill?.Name ?? (mode == CaptureMode.Shadow ? "Corte Sombrio" : "Investida Feral")
        };

        if (!battle.CapturedInBattle.Any(c => c.PlayerId == owner.Id && c.Companion.Name.Equals(comp.Name, StringComparison.OrdinalIgnoreCase)))
        {
            battle.CapturedInBattle.Add(new BattleCaptureRecord(owner.Id, comp));
        }

        if (!owner.CapturedCompanions.Any(c => c.Name.Equals(comp.Name, StringComparison.OrdinalIgnoreCase) && c.Mode == mode))
        {
            owner.CapturedCompanions.Add(comp);
            while (owner.CapturedCompanions.Count > 6)
                owner.CapturedCompanions.RemoveAt(0);
        }

        return comp;
    }

    private static int ApplyDamageOperation(
        BattleState battle,
        CombatantState attacker,
        CombatantState target,
        EffectOperation op,
        Random rng,
        List<string> tickEvents,
        string? skillName,
        string? overrideFxKind = null,
        bool allowCounter = true)
    {
        var activeDom = battle.ActiveDomain is { RemainingTurns: > 0 } d ? d : null;

        // Regra de Domínio: Santuário Malevolente / Acerto Garantido ignora 100% da esquiva e cegueira!
        var guaranteedHit = activeDom is { Rule: DomainRuleKind.GuaranteedHitSlash } && activeDom.OwnerSide == attacker.Side;
        if (!guaranteedHit)
        {
            var missChance = (target.Derived.EvadeChance * 0.5) + (attacker.HasStatus(StatusEffectKind.Blind) ? 0.30 : 0.0);
            if (rng.NextDouble() < Math.Min(0.75, missChance))
            {
                battle.AddVisualEvent(attacker.Id, target.Id, "miss", 0, false, "ESQUIVA!", op.Element);
                RecordLog(battle, tickEvents, $"{attacker.Name} errou o golpe em {target.Name}!");
                return 0;
            }
        }

        // Verifica Armadilhas Ocultas (SetTrap) posicionadas pelo lado defensor antes do golpe conectar!
        var trapDamageReduction = 1.0;
        if (allowCounter && attacker.Side != target.Side && battle.ActiveTraps.Count > 0)
        {
            var trap = battle.ActiveTraps.FirstOrDefault(t => t.OwnerSide == target.Side && t.RemainingTurns > 0);
            if (trap is not null)
            {
                battle.ActiveTraps.Remove(trap);
                var trapOwner = battle.Combatants.FirstOrDefault(c => c.Id == trap.OwnerId) ?? target;
                battle.AddVisualEvent(trapOwner.Id, attacker.Id, "trap", 0, true, $"ARMADILHA: {trap.Name.ToUpperInvariant()}!", trap.Element);
                RecordLog(battle, tickEvents, $"[ARMADILHA ATIVADA!] [{trap.Name}] disparou contra {attacker.Name}!");

                switch (trap.Kind)
                {
                    case TrapKind.MirrorForce:
                        trapDamageReduction = 0.40;
                        foreach (var foe in battle.Combatants.Where(c => c.Side == attacker.Side && c.IsAlive).ToList())
                        {
                            ApplyDamageOperation(battle, trapOwner, foe, new EffectOperation
                            {
                                Op = EffectOp.Damage, ScalingStat = trap.ScalingStat, Multiplier = trap.Multiplier * 0.90, DamageType = DamageType.Magical, Element = trap.Element
                            }, rng, tickEvents, trap.Name, "lightning", allowCounter: false);
                        }
                        break;

                    case TrapKind.StunSnare:
                        trapDamageReduction = 0.65;
                        ApplyDamageOperation(battle, trapOwner, attacker, new EffectOperation
                        {
                            Op = EffectOp.Damage, ScalingStat = trap.ScalingStat, Multiplier = trap.Multiplier * 0.85, DamageType = DamageType.Physical, Element = trap.Element
                        }, rng, tickEvents, trap.Name, "lightning", allowCounter: false);
                        if (attacker.IsAlive)
                        {
                            ApplyOrRefreshStatus(attacker, new ActiveStatusEffect { Kind = StatusEffectKind.Stun, RemainingTurns = 1, Potency = 1.0 });
                            attacker.Atb = Math.Max(0, attacker.Atb - 350);
                        }
                        break;

                    case TrapKind.CounterExplosion:
                        ApplyDamageOperation(battle, trapOwner, attacker, new EffectOperation
                        {
                            Op = EffectOp.Damage, ScalingStat = trap.ScalingStat, Multiplier = trap.Multiplier * 1.10, DamageType = DamageType.Magical, Element = ElementType.Fire
                        }, rng, tickEvents, trap.Name, "fire", allowCounter: false);
                        if (attacker.IsAlive)
                        {
                            ApplyOrRefreshStatus(attacker, new ActiveStatusEffect { Kind = StatusEffectKind.Burn, RemainingTurns = 3, Potency = 0.14 });
                            attacker.ArmorBrokenTurns = Math.Max(attacker.ArmorBrokenTurns, 3);
                            attacker.ArmorBreakPercent = Math.Max(attacker.ArmorBreakPercent, 0.28);
                        }
                        break;

                    default: // DrainSeal
                        trapDamageReduction = 0.70;
                        var drain = Math.Min(attacker.Mp, 25);
                        attacker.Mp -= drain;
                        trapOwner.Mp = Math.Min(trapOwner.MaxMp, trapOwner.Mp + drain);
                        trapOwner.Hp = Math.Min(trapOwner.MaxHp, trapOwner.Hp + Math.Max(15, (int)Math.Round(trapOwner.MaxHp * 0.14)));
                        if (attacker.IsAlive)
                            ApplyOrRefreshStatus(attacker, new ActiveStatusEffect { Kind = StatusEffectKind.Silence, RemainingTurns = 2, Potency = 1.0 });
                        ApplyDamageOperation(battle, trapOwner, attacker, new EffectOperation
                        {
                            Op = EffectOp.Damage, ScalingStat = trap.ScalingStat, Multiplier = trap.Multiplier * 0.80, DamageType = DamageType.Magical, Element = trap.Element
                        }, rng, tickEvents, trap.Name, "devour", allowCounter: false);
                        break;
                }

                if (!attacker.IsAlive)
                    return 0;
            }
        }

        double offensivePower;
        double defensivePower;
        if (op.DamageType == DamageType.Magical)
        {
            offensivePower = (attacker.Derived.Matk + GetEffectiveStat(attacker, op.ScalingStat)) * 0.56;
            defensivePower = target.Derived.Mdef * 0.72 * (target.ArmorBrokenTurns > 0 ? (1.0 - target.ArmorBreakPercent) : 1.0);
        }
        else
        {
            offensivePower = (attacker.Derived.Atk + GetEffectiveStat(attacker, op.ScalingStat)) * 0.56;
            defensivePower = target.Derived.Def * 0.76 * (target.ArmorBrokenTurns > 0 ? (1.0 - target.ArmorBreakPercent) : 1.0);
        }

        var transformMult = 1.0 + attacker.TransformDamageBonus;

        // Voto Vinculativo ofensivo (NoHealDoublePower +55% dano, +25% crit | Roda Adaptativa +30% revide)
        var vowOffMult = (attacker.BindingVowTurns > 0 && attacker.ActiveVow == BindingVowKind.NoHealDoublePower) ? 1.55 : 1.0;
        var revengeMult = (attacker.AdaptiveWheelTurns > 0 && attacker.AdaptedRevengeTargetId == target.Id) ? 1.30 : 1.0;
        var vowDefMult = (target.BindingVowTurns > 0 && target.ActiveVow == BindingVowKind.GlassCannonOverclock) ? 1.30 : 1.0;
        if (target.TurnsTaken == 0 && target.BuildVows.Contains(BuildBindingVowId.TurnOneRevealMastery))
            vowDefMult *= 1.15;
        if (target.ShieldHp <= 0 && target.BuildVows.Contains(BuildBindingVowId.DualClassFocus))
            vowDefMult *= 1.15;
        var adaptiveMult = (target.AdaptiveWheelTurns > 0 && target.AdaptedElements.Contains(op.Element))
            ? (1.0 - Math.Clamp(target.AdaptiveDamageReduction, 0.25, 0.60))
            : 1.0;

        var domainMult = 1.0;
        if (activeDom is not null)
        {
            if (activeDom.OwnerSide == attacker.Side)
            {
                domainMult = 1.0 + (activeDom.Potency * 0.55);
                if (activeDom.Rule == DomainRuleKind.ShadowMonarch && attacker.IsSummon)
                    domainMult *= 1.45; // Domínio do Monarca / Santuário Primordial fortalece sombras e bestas em +45%!
            }
            else
            {
                if (activeDom.Rule == DomainRuleKind.ConquerorPressure)
                    domainMult *= 0.75; // Pressão do Conquistador reduz dano inimigo em 25%!
                if (activeDom.Rule == DomainRuleKind.AntiMagicZone && op.DamageType == DamageType.Magical)
                    domainMult *= 0.55; // Zona Antimagia reduz dano mágico inimigo em 45%!
            }
        }
        var markMult = target.MarkedRemainingTurns > 0 ? 1.0 + target.MarkedBonusDamage : 1.0;

        var classActionMod = attacker.PendingActionMod;
        var classOffMult = classActionMod?.DamageMultiplier ?? 1.0;
        var baseDamage = Math.Max(3.0, ((offensivePower * 2.1) - defensivePower) * Math.Max(0.25, op.Multiplier) * classOffMult * transformMult * vowOffMult * revengeMult * vowDefMult * adaptiveMult * domainMult * markMult * trapDamageReduction);
        var variance = 0.92 + (rng.NextDouble() * 0.16);
        var domainCritBonus = (activeDom is { Rule: DomainRuleKind.SensoryOverload } && activeDom.OwnerSide == attacker.Side) ? 0.15 : 0.0;
        var vowCritBonus = (attacker.BindingVowTurns > 0 && attacker.ActiveVow == BindingVowKind.NoHealDoublePower) ? 0.25 : 0.0;
        var absoluteExecActive = attacker.BindingVowTurns > 0 && attacker.ActiveVow == BindingVowKind.AbsoluteExecution && ((double)target.Hp / Math.Max(1, target.MaxHp) <= 0.50);
        var effectiveCritChance = attacker.Derived.CritChance + (target.MarkedRemainingTurns > 0 ? 0.12 : 0.0) + domainCritBonus + vowCritBonus + (classActionMod?.BonusCritChance ?? 0.0);
        var isCrit = absoluteExecActive || (classActionMod?.GuaranteedCrit == true) || rng.NextDouble() < Math.Min(0.85, effectiveCritChance);
        var damage = baseDamage * variance * (isCrit ? 1.60 : 1.0);
        if (isCrit && target.BuildVows.Contains(BuildBindingVowId.GlassPhenomenon))
            damage *= 1.20;

        if (target.IsDefending)
            damage *= 0.55;
        if (target.CounterStanceTurns > 0)
            damage *= 0.60;
        if (!absoluteExecActive && op.DamageType == DamageType.Physical && target.HasStatus(StatusEffectKind.Barrier))
            damage *= 0.65;
        if (!absoluteExecActive && op.DamageType == DamageType.Magical && target.HasStatus(StatusEffectKind.MBarrier))
            damage *= 0.65;

        // Voto do Mártir: um aliado com MartyrShield absorve 40% do dano destinado a outro aliado!
        if (allowCounter && target.Side != attacker.Side)
        {
            var martyr = battle.Combatants.FirstOrDefault(c =>
                c.Side == target.Side && c.Id != target.Id && c.IsAlive &&
                c.BindingVowTurns > 0 && c.ActiveVow == BindingVowKind.MartyrShield);
            if (martyr is not null)
            {
                var redirected = Math.Max(1, (int)Math.Round(damage * 0.40));
                damage -= redirected;
                var mAbs = Math.Min(martyr.ShieldHp, redirected);
                martyr.ShieldHp -= mAbs;
                martyr.Hp = Math.Max(1, martyr.Hp - (redirected - mAbs));
                battle.AddVisualEvent(martyr.Id, target.Id, "shield", redirected, false, $"MÁRTIR -{redirected}", ElementType.Holy);
                RecordLog(battle, tickEvents, $"[VOTO DO MÁRTIR] {martyr.Name} absorveu {redirected} de dano por {target.Name}!");
            }
        }

        var preInterceptDamage = Math.Max(1, (int)Math.Round(damage));
        var classIntercept = allowCounter && attacker.Side != target.Side
            ? InvokeClassEnginesOnDamaged(battle, target, attacker, preInterceptDamage, op.Element, rng, tickEvents)
            : new DamageInterceptContext();

        if (classIntercept.GrantSelfShield > 0)
            target.ShieldHp += classIntercept.GrantSelfShield;
        if (classIntercept.HealSelf > 0 && !(target.BindingVowTurns > 0 && target.ActiveVow == BindingVowKind.NoHealDoublePower))
            target.Hp = Math.Min(target.MaxHp, target.Hp + classIntercept.HealSelf);
        if (classIntercept.RestoreSelfMp > 0)
            target.Mp = Math.Min(target.MaxMp, target.Mp + classIntercept.RestoreSelfMp);
        if (classIntercept.CounterDamage > 0 && attacker.IsAlive)
        {
            attacker.Hp = Math.Max(0, attacker.Hp - classIntercept.CounterDamage);
            battle.AddVisualEvent(target.Id, attacker.Id, "counter", classIntercept.CounterDamage, false, $"{classIntercept.CounterLabel ?? "REVIDE"} -{classIntercept.CounterDamage}", classIntercept.CounterElement);
        }
        if (classIntercept.NegateHitCompletely)
        {
            battle.AddVisualEvent(attacker.Id, target.Id, "miss", 0, false, "ANULADO!", op.Element);
            return 0;
        }

        damage *= classIntercept.IncomingDamageMultiplier;
        var finalDamage = Math.Max(1, (int)Math.Round(damage));
        var absorbed = 0;
        var ignoreShields = op.Mutator == SkillMutatorKind.IgnoreShields || (classActionMod?.IgnoreShields == true);
        if (target.ShieldHp > 0 && !ignoreShields)
        {
            absorbed = Math.Min(target.ShieldHp, finalDamage);
            target.ShieldHp -= absorbed;
            finalDamage -= absorbed;
        }

        target.Hp = Math.Max(0, target.Hp - finalDamage);
        attacker.Threat += finalDamage + absorbed;

        // Voto Vinculativo: conversão parcial de dano em Escudo + Pedra Angular de Crítico->Escudo
        var dmgToShieldPct = GetBuildVowDamageToShieldPercent(attacker);
        if (dmgToShieldPct > 0 && finalDamage > 0 && attacker.IsAlive)
        {
            var vowShield = Math.Max(2, (int)Math.Round(finalDamage * dmgToShieldPct));
            attacker.ShieldHp += vowShield;
        }
        if (isCrit && attacker.IsAlive && attacker.ActiveKeystones.Contains(KeystoneRuleKind.CritsGrantShield))
        {
            attacker.ShieldHp += Math.Max(6, (int)Math.Round(finalDamage * 0.25));
        }

        // Sentença Retardada (DelayedSeal): grava todo dano recebido de qualquer aliado para detonação futura!
        if (target.DelayedSeal is { RemainingTurns: > 0 } seal && finalDamage > 0)
        {
            var markBoost = target.MarkedRemainingTurns > 0 ? 1.50 : 1.0;
            var recorded = Math.Max(1, (int)Math.Round(finalDamage * seal.RecordPercent * markBoost));
            seal.RecordedDamage += recorded;
        }

        // Roda da Adaptação (AdaptiveWheel): gira ao receber dano de um novo elemento, curando +12% e registrando adaptação!
        if (target.IsAlive && target.AdaptiveWheelTurns > 0 && (finalDamage > 0 || absorbed > 0))
        {
            target.AdaptedRevengeTargetId = attacker.Id;
            if (target.AdaptedElements.Add(op.Element))
            {
                var wheelHeal = Math.Max(10, (int)Math.Round(target.MaxHp * 0.12));
                if (!(target.BindingVowTurns > 0 && target.ActiveVow == BindingVowKind.NoHealDoublePower))
                    target.Hp = Math.Min(target.MaxHp, target.Hp + wheelHeal);
                battle.AddVisualEvent(target.Id, target.Id, "domain", wheelHeal, true, $"RODA ADAPTOU: {PtBrLabels.FormatElement(op.Element).ToUpperInvariant()}!", op.Element);
                RecordLog(battle, tickEvents, $"[RODA GIROU!] {target.Name} adaptou-se a {PtBrLabels.FormatElement(op.Element)} (-{(int)(target.AdaptiveDamageReduction * 100)}% dano futuro, +{wheelHeal} HP)!");
            }
        }

        var critTag = isCrit ? " [CRÍTICO!]" : string.Empty;
        var shieldTag = absorbed > 0 ? $" (Escudo -{absorbed})" : string.Empty;
        var defTag = target.IsDefending ? " (Defendido)" : string.Empty;
        var actionLabel = skillName is null ? "golpeou" : $"atingiu ({skillName})";
        var fxKind = !string.IsNullOrWhiteSpace(overrideFxKind)
            ? overrideFxKind
            : (op.DamageType == DamageType.Magical ? "magic" : "attack");
        var popupLabel = isCrit ? $"CRÍT -{finalDamage}!" : (absorbed > 0 && finalDamage == 0 ? "BLOQUEIO!" : $"-{finalDamage}");
        battle.AddVisualEvent(attacker.Id, target.Id, fxKind, finalDamage, isCrit, popupLabel, op.Element);

        RecordLog(battle, tickEvents, $"{attacker.Name} {actionLabel} {target.Name} causando {finalDamage} de dano{critTag}{shieldTag}{defTag}.");

        // Dispara passivas reativas, Motores de Classe e Individualidade (OnHit / OnCrit / OnDamaged)
        InvokeClassEnginesOnAfterDamage(battle, attacker, target, finalDamage, isCrit, op.Element, rng, tickEvents);
        TriggerPassives(battle, attacker, target, PassiveTriggerEvent.OnHit, rng, tickEvents);
        TryTriggerInnateOnEvent(battle, attacker, target, PassiveTriggerEvent.OnHit, rng, tickEvents);
        if (isCrit)
        {
            TriggerPassives(battle, attacker, target, PassiveTriggerEvent.OnCrit, rng, tickEvents);
            TryTriggerInnateOnEvent(battle, attacker, target, PassiveTriggerEvent.OnCrit, rng, tickEvents);
        }
        if (finalDamage > 0 && target.IsAlive)
        {
            TriggerPassives(battle, target, attacker, PassiveTriggerEvent.OnDamaged, rng, tickEvents);
            TryTriggerInnateOnEvent(battle, target, attacker, PassiveTriggerEvent.OnDamaged, rng, tickEvents);
            CheckBossPhaseTransitions(battle, target, tickEvents);
        }

        if ((finalDamage > 0 || absorbed > 0) && target.IsAlive)
        {
            // Escudo Refletor (ReflectShield): devolve percentual do dano (inclusive absorvido pelo escudo!) ao atacante!
            if (allowCounter && target.ReflectShieldTurns > 0 && attacker.IsAlive && attacker.Side != target.Side)
            {
                var reflected = Math.Max(3, (int)Math.Round((finalDamage + absorbed) * target.ReflectPercent));
                attacker.Hp = Math.Max(0, attacker.Hp - reflected);
                battle.AddVisualEvent(target.Id, attacker.Id, "counter", reflected, false, $"REFLETIDO -{reflected}", ElementType.Arcane);
                RecordLog(battle, tickEvents, $"[ESCUDO REFLETOR] {target.Name} refletiu {reflected} de dano em {attacker.Name}!");
            }

            // Contra-Golpe Reativo (CounterStance)
            if (allowCounter && target.CounterStanceTurns > 0 && attacker.IsAlive && attacker.Side != target.Side)
            {
                target.CounterStanceTurns--;
                battle.AddVisualEvent(target.Id, attacker.Id, "counter", 0, true, "CONTRA-GOLPE!", target.CounterStanceElement);
                RecordLog(battle, tickEvents, $"[CONTRA-GOLPE!] {target.Name} aparou o ataque e revidou contra {attacker.Name}!");
                ApplyDamageOperation(battle, target, attacker, new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = target.CounterStanceStat,
                    Multiplier = target.CounterStanceMultiplier,
                    DamageType = DamageType.Physical,
                    Element = target.CounterStanceElement
                }, rng, tickEvents, "Contra-Golpe", "slash", allowCounter: false);
            }
        }

        // Regras reativas do Domínio Ativo ao acertar!
        if (allowCounter && finalDamage > 0 && activeDom is not null && activeDom.OwnerSide == attacker.Side)
        {
            if (activeDom.Rule == DomainRuleKind.AlchemyMatrix && attacker.IsAlive)
            {
                var convHeal = Math.Max(4, (int)Math.Round(finalDamage * 0.20));
                attacker.Hp = Math.Min(attacker.MaxHp, attacker.Hp + convHeal);
                attacker.Mp = Math.Min(attacker.MaxMp, attacker.Mp + Math.Max(2, convHeal / 4));
            }
            else if (activeDom.Rule == DomainRuleKind.BladeBarrage && target.IsAlive)
            {
                var bladeDmg = Math.Max(5, (int)Math.Round(finalDamage * 0.28));
                target.Hp = Math.Max(0, target.Hp - bladeDmg);
                battle.AddVisualEvent(activeDom.OwnerId, target.Id, "slash", bladeDmg, false, $"FORJA -{bladeDmg}", activeDom.Element);
                RecordLog(battle, tickEvents, $"[{activeDom.Name}] disparou uma lâmina projetada atingindo {target.Name} (-{bladeDmg})!");
            }
        }

        if (!target.IsAlive)
        {
            RecordLog(battle, tickEvents, $"{target.Name} foi derrotado!");

            // Se o monstro estava marcado para Captura (Treinador) ou Extração (Monarca das Sombras), concretiza ao abater!
            if (target.CaptureMarkMode != CaptureMode.None && !string.IsNullOrWhiteSpace(target.CaptureMarkOwnerId) && !target.IsPlayer && !target.IsRaidBoss)
            {
                var capturer = battle.Combatants.FirstOrDefault(c => c.Id == target.CaptureMarkOwnerId);
                if (capturer is not null)
                {
                    var comp = RegisterCapturedCompanion(battle, capturer, target, target.CaptureMarkMode, op.Element);
                    var verb = target.CaptureMarkMode == CaptureMode.Shadow ? "ERGAM-SE! Sombra extraída" : "CAPTURADO AO VENCER";
                    battle.AddVisualEvent(capturer.Id, target.Id, "capture", target.Level, true, $"{verb}: {comp.Name}!", ElementType.Arcane);
                    RecordLog(battle, tickEvents, $"[{verb}!] {capturer.Name} adicionou [{comp.Name}] (Nv.{comp.Level}) à sua equipe permanente!");
                }
            }

            InvokeClassEnginesOnKill(battle, attacker, target, rng, tickEvents);
            TriggerPassives(battle, attacker, target, PassiveTriggerEvent.OnKill, rng, tickEvents);
            TryTriggerInnateOnEvent(battle, attacker, target, PassiveTriggerEvent.OnKill, rng, tickEvents);
            if (attacker.ActiveKeystones.Contains(KeystoneRuleKind.DomainExtendsOnKill) && battle.ActiveDomain is { RemainingTurns: > 0 } kDom && kDom.OwnerSide == attacker.Side)
            {
                kDom.RemainingTurns = Math.Min(7, kDom.RemainingTurns + 1);
            }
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
        if (!owner.IsAlive || battle.PassiveTriggerDepth >= 2)
            return;

        battle.PassiveTriggerDepth++;
        try
        {
            foreach (var skill in owner.Skills.Where(s => s.Kind == SkillKind.Passive).ToList())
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
                        var isSelfOp = sub.Op is EffectOp.Heal or EffectOp.RestoreMp or EffectOp.Shield
                                           or EffectOp.GainCharge or EffectOp.CounterStance or EffectOp.ReflectShield
                                           or EffectOp.Overdrive or EffectOp.TimeRewind or EffectOp.SoulLink
                                           or EffectOp.Summon or EffectOp.SummonCaptured or EffectOp.Transform
                                           or EffectOp.SetTrap or EffectOp.BindingVow or EffectOp.AdaptiveWheel
                                           or EffectOp.EchoLoop or EffectOp.ThreatMod
                                       || (sub.Op == EffectOp.AtbShift && sub.Delta > 0)
                                       || (sub.Op == EffectOp.StatMod && sub.Percent >= 0)
                                       || (sub.Op == EffectOp.Dispel && !string.Equals(sub.DispelKind, "buff", StringComparison.OrdinalIgnoreCase))
                                       || (sub.Op == EffectOp.ApplyStatus && !IsDebuff(sub.Status));

                        CombatantState? subTarget;
                        if (isSelfOp)
                        {
                            subTarget = owner;
                        }
                        else if (other.Side != owner.Side && other.IsAlive)
                        {
                            subTarget = other;
                        }
                        else
                        {
                            subTarget = battle.Combatants.FirstOrDefault(c => c.Side != owner.Side && c.IsAlive);
                        }

                        if (subTarget is not null && (subTarget.IsAlive || isSelfOp))
                        {
                            ExecuteOperation(battle, owner, subTarget, sub, 0, rng, tickEvents, skill.Name);
                        }
                    }
                }
            }
        }
        finally
        {
            battle.PassiveTriggerDepth = Math.Max(0, battle.PassiveTriggerDepth - 1);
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
                if (actor.BindingVowTurns > 0 && actor.ActiveVow == BindingVowKind.NoHealDoublePower)
                    continue;
                var heal = Math.Max(3, (int)Math.Round(actor.MaxHp * Math.Max(0.05, status.Potency)));
                actor.Hp = Math.Min(actor.MaxHp, actor.Hp + heal);
                RecordLog(battle, tickEvents, $"[Regen] {actor.Name} recuperou +{heal} HP.");
            }
            else if (status.Kind is StatusEffectKind.Poison or StatusEffectKind.Burn)
            {
                var dotPct = actor.IsRaidBoss ? Math.Min(0.035, Math.Max(0.02, status.Potency * 0.45)) : Math.Max(0.06, status.Potency);
                var dot = Math.Max(3, (int)Math.Round(actor.MaxHp * dotPct));
                actor.Hp = Math.Max(0, actor.Hp - dot);
                RecordLog(battle, tickEvents, $"[{FormatStatusPtBr(status.Kind)}] {actor.Name} sofreu {dot} de dano.");
                if (!actor.IsAlive)
                {
                    RecordLog(battle, tickEvents, $"{actor.Name} sucumbiu a {FormatStatusPtBr(status.Kind)}!");
                    return;
                }
            }
        }

        // Pulso do Domínio Ativo na Arena (com regras próprias por DomainRuleKind!)
        if (battle.ActiveDomain is { RemainingTurns: > 0 } domain)
        {
            if (actor.Side == domain.OwnerSide)
            {
                switch (domain.Rule)
                {
                    case DomainRuleKind.SacredSanctuary:
                    {
                        var heal = Math.Max(8, (int)Math.Round(actor.MaxHp * 0.10));
                        actor.Hp = Math.Min(actor.MaxHp, actor.Hp + heal);
                        RecordLog(battle, tickEvents, $"[{domain.Name}] abençoou {actor.Name} (+{heal} Vida).");
                        break;
                    }
                    case DomainRuleKind.ShadowMonarch when actor.IsSummon:
                    {
                        var heal = Math.Max(8, (int)Math.Round(actor.MaxHp * 0.12));
                        actor.Hp = Math.Min(actor.MaxHp, actor.Hp + heal);
                        actor.Atb = Math.Min(StatsCalculator.AtbMax, actor.Atb + 120);
                        RecordLog(battle, tickEvents, $"[{domain.Name}] fortaleceu a invocação {actor.Name} (+{heal} HP)!");
                        break;
                    }
                    case DomainRuleKind.AlchemyMatrix:
                    {
                        var deb = actor.Statuses.FirstOrDefault(s => IsDebuff(s.Kind));
                        if (deb is not null) actor.Statuses.Remove(deb);
                        actor.Mp = Math.Min(actor.MaxMp, actor.Mp + 6);
                        break;
                    }
                    case DomainRuleKind.PsychicGravity:
                    {
                        var sh = Math.Max(8, (int)Math.Round(actor.MaxHp * 0.08));
                        actor.ShieldHp += sh;
                        break;
                    }
                    default:
                    {
                        if (domain.Element == ElementType.Holy)
                        {
                            var heal = Math.Max(5, (int)Math.Round(actor.MaxHp * 0.06));
                            actor.Hp = Math.Min(actor.MaxHp, actor.Hp + heal);
                            RecordLog(battle, tickEvents, $"[{domain.Name}] regenerou +{heal} Vida de {actor.Name}.");
                        }
                        else
                        {
                            actor.Atb = Math.Min(StatsCalculator.AtbMax, actor.Atb + 75);
                        }
                        break;
                    }
                }
            }
            else if (actor.IsAlive)
            {
                var domPct = domain.Rule switch
                {
                    DomainRuleKind.GuaranteedHitSlash => actor.IsRaidBoss ? 0.035 : 0.085,
                    DomainRuleKind.PsychicGravity => actor.IsRaidBoss ? 0.032 : 0.080,
                    _ => actor.IsRaidBoss ? 0.025 : 0.055
                };
                var domDmg = Math.Max(4, (int)Math.Round(actor.MaxHp * domPct));
                actor.Hp = Math.Max(0, actor.Hp - domDmg);
                battle.AddVisualEvent(domain.OwnerId, actor.Id, domain.Rule == DomainRuleKind.GuaranteedHitSlash ? "slash" : "domain", domDmg, false, $"-{domDmg}", domain.Element);
                RecordLog(battle, tickEvents, $"[{domain.Name}] puniu {actor.Name} causando {domDmg} de dano.");

                if (actor.IsAlive)
                {
                    if (domain.Rule == DomainRuleKind.SensoryOverload && rng.NextDouble() < 0.35)
                        ApplyOrRefreshStatus(actor, new ActiveStatusEffect { Kind = StatusEffectKind.Silence, RemainingTurns = 1, Potency = 1.0 });
                    else if (domain.Rule == DomainRuleKind.ConquerorPressure && rng.NextDouble() < 0.28)
                        ApplyOrRefreshStatus(actor, new ActiveStatusEffect { Kind = StatusEffectKind.Stun, RemainingTurns = 1, Potency = 1.0 });
                    else if (domain.Rule == DomainRuleKind.AntiMagicZone)
                        actor.Mp = Math.Max(0, actor.Mp - 12);
                    else if (domain.Rule == DomainRuleKind.SacredSanctuary && rng.NextDouble() < 0.35)
                        ApplyOrRefreshStatus(actor, new ActiveStatusEffect { Kind = StatusEffectKind.Blind, RemainingTurns = 1, Potency = 0.35 });
                }

                if (!actor.IsAlive)
                {
                    RecordLog(battle, tickEvents, $"{actor.Name} sucumbiu ao domínio [{domain.Name}]!");
                    return;
                }
            }
        }

        // Voto Vinculativo NoHealDoublePower gera +2 Cargas de Classe no início do turno!
        if (actor.BindingVowTurns > 0 && actor.ActiveVow == BindingVowKind.NoHealDoublePower)
        {
            actor.ClassCharges = Math.Min(CombatantState.MaxClassCharges, actor.ClassCharges + 2);
        }

        InvokeClassEnginesTurnStart(battle, actor, rng, tickEvents);
        TriggerPassives(battle, actor, actor, PassiveTriggerEvent.OnTurnStart, rng, tickEvents);
        TryTriggerInnateOnEvent(battle, actor, actor, PassiveTriggerEvent.OnTurnStart, rng, tickEvents);
    }

    private static double GetAtbSpeedMultiplier(CombatantState combatant, BattleState? battle = null)
    {
        if (combatant.HasStatus(StatusEffectKind.Stop))
            return 0.0;

        var mult = 1.0 + GetBuildVowAtbBonus(combatant);
        if (battle is not null)
            mult *= GetClassEnginesAtbMultiplier(battle, combatant);
        if (combatant.HasStatus(StatusEffectKind.Haste))
            mult *= 1.50;
        if (combatant.HasStatus(StatusEffectKind.Slow))
            mult *= 0.60;
        if (combatant.BindingVowTurns > 0 && combatant.ActiveVow == BindingVowKind.GlassCannonOverclock)
            mult *= 1.60; // Voto do Relâmpago: +60% velocidade BTA!

        if (battle?.ActiveDomain is { RemainingTurns: > 0 } dom)
        {
            if (dom.Rule == DomainRuleKind.SensoryOverload && combatant.Side != dom.OwnerSide)
                mult *= 0.55; // Sobrecarga Sensorial (Vazio Ilimitado): -45% velocidade BTA inimiga!
            else if (dom.Rule == DomainRuleKind.TimeFreeze)
                mult *= combatant.Side == dom.OwnerSide ? 1.35 : 0.35; // Parada Temporal!
        }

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

    private static void DecrementTurnStatuses(CombatantState combatant, BattleState? battle = null, List<string>? tickEvents = null, Random? rng = null)
    {
        DecrementV6TurnState(combatant, battle, rng, tickEvents);
        for (var i = combatant.Statuses.Count - 1; i >= 0; i--)
        {
            combatant.Statuses[i].RemainingTurns--;
            if (combatant.Statuses[i].RemainingTurns <= 0)
            {
                combatant.Statuses.RemoveAt(i);
            }
        }

        if (combatant.TransformRemainingTurns > 0)
        {
            combatant.TransformRemainingTurns--;
            if (combatant.TransformRemainingTurns <= 0)
            {
                var ended = combatant.ActiveFormName;
                combatant.ActiveFormName = null;
                combatant.TransformDamageBonus = 0;
                if (battle is not null && tickEvents is not null && !string.IsNullOrWhiteSpace(ended))
                    RecordLog(battle, tickEvents, $"[{ended}] dissipou-se de {combatant.Name}.");
            }
        }

        if (combatant.MarkedRemainingTurns > 0)
        {
            combatant.MarkedRemainingTurns--;
            if (combatant.MarkedRemainingTurns <= 0)
                combatant.MarkedBonusDamage = 0;
        }

        if (combatant.ReflectShieldTurns > 0)
        {
            combatant.ReflectShieldTurns--;
            if (combatant.ReflectShieldTurns <= 0)
                combatant.ReflectPercent = 0;
        }

        if (combatant.ArmorBrokenTurns > 0)
        {
            combatant.ArmorBrokenTurns--;
            if (combatant.ArmorBrokenTurns <= 0)
                combatant.ArmorBreakPercent = 0;
        }

        if (combatant.BindingVowTurns > 0)
        {
            combatant.BindingVowTurns--;
            if (combatant.BindingVowTurns <= 0)
            {
                var endedVow = combatant.ActiveVow;
                combatant.ActiveVow = null;
                if (battle is not null && tickEvents is not null && endedVow.HasValue)
                    RecordLog(battle, tickEvents, $"O Voto Vinculativo de {combatant.Name} encerrou-se.");
            }
        }

        if (combatant.AdaptiveWheelTurns > 0)
        {
            combatant.AdaptiveWheelTurns--;
            if (combatant.AdaptiveWheelTurns <= 0)
            {
                combatant.AdaptedElements.Clear();
                combatant.AdaptiveDamageReduction = 0;
                combatant.AdaptedRevengeTargetId = null;
                if (battle is not null && tickEvents is not null)
                    RecordLog(battle, tickEvents, $"A Roda da Adaptação de {combatant.Name} dissipou-se.");
            }
        }

        // Detonação da Sentença Retardada (DelayedSeal) ao chegar a 0 turnos — ignora Escudos!
        if (combatant.DelayedSeal is { RemainingTurns: > 0 } dSeal)
        {
            dSeal.RemainingTurns--;
            if (dSeal.RemainingTurns <= 0 && combatant.IsAlive)
            {
                var detonation = Math.Max(20, dSeal.RecordedDamage + dSeal.BaseBonusDamage);
                combatant.Hp = Math.Max(0, combatant.Hp - detonation);
                if (combatant.Statuses.Any(s => !IsDebuff(s.Kind)))
                {
                    combatant.ArmorBrokenTurns = Math.Max(combatant.ArmorBrokenTurns, 3);
                    combatant.ArmorBreakPercent = Math.Max(combatant.ArmorBreakPercent, 0.35);
                }
                battle?.AddVisualEvent(dSeal.OwnerId, combatant.Id, "anomaly", detonation, true, $"SENTENÇA -{detonation}!", dSeal.Element);
                if (battle is not null && tickEvents is not null)
                {
                    RecordLog(battle, tickEvents, $"[DETONAÇÃO: {dSeal.Name}!] Selo explodiu em {combatant.Name} ignorando escudos: -{detonation} HP (gravado: {dSeal.RecordedDamage} + base: {dSeal.BaseBonusDamage})!");
                    if (!combatant.IsAlive)
                        RecordLog(battle, tickEvents, $"{combatant.Name} foi aniquilado pela Sentença [{dSeal.Name}]!");
                }
                combatant.DelayedSeal = null;
            }
        }

        if (battle is not null)
        {
            for (var i = battle.ActiveTraps.Count - 1; i >= 0; i--)
            {
                if (battle.ActiveTraps[i].OwnerId == combatant.Id)
                {
                    battle.ActiveTraps[i].RemainingTurns--;
                    if (battle.ActiveTraps[i].RemainingTurns <= 0)
                        battle.ActiveTraps.RemoveAt(i);
                }
            }
        }

        if (battle?.ActiveDomain is { RemainingTurns: > 0 } dom && dom.OwnerId == combatant.Id)
        {
            dom.RemainingTurns--;
            if (dom.RemainingTurns <= 0)
            {
                battle.ActiveDomain = null;
                if (tickEvents is not null)
                    RecordLog(battle, tickEvents, $"O domínio [{dom.Name}] dissipou-se da arena.");
            }
        }

        if (combatant.IsSummon && combatant.SummonRemainingTurns > 0)
        {
            combatant.SummonRemainingTurns--;
            if (combatant.SummonRemainingTurns <= 0)
            {
                combatant.Hp = 0;
                if (battle is not null && tickEvents is not null)
                    RecordLog(battle, tickEvents, $"A invocação [{combatant.Name}] retornou ao plano etéreo.");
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

    public static string FormatStatusPtBr(StatusEffectKind kind) => PtBrLabels.FormatStatus(kind);

    private static void UpdateOutcome(BattleState battle, List<string> tickEvents)
    {
        if (battle.Outcome != BattleOutcome.Ongoing)
            return;

        var anyAllyAlive = battle.Combatants.Any(c => c.Side == CombatantSide.Allies && !c.IsSummon && c.IsAlive);
        var anyEnemyAlive = battle.Combatants.Any(c => c.Side == CombatantSide.Enemies && !c.IsSummon && c.IsAlive);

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
