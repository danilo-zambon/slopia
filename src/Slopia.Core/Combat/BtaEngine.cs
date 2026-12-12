using Slopia.Core.Models;

namespace Slopia.Core.Combat;

/// <summary>
/// Motor determinístico de Combate BTA (Batalha em Tempo Ativo) multiplayer.
/// Executado exclusivamente pelo servidor a cada tick (20 Hz).
/// </summary>
public static class BtaEngine
{
    /// <summary>
    /// 15 segundos a 20 ticks/s antes da proteção anti-AFK colocar o jogador em postura de Defesa.
    /// </summary>
    public const int AntiAfkTicks = 300;

    /// <summary>
    /// Permite que um jogador pré-selecione (fila) sua próxima ação mesmo antes de a barra atingir 1000.
    /// </summary>
    public static bool QueueAction(BattleState battle, string combatantId, BattleActionType action, string? targetId)
    {
        if (battle.Outcome != BattleOutcome.Ongoing)
            return false;

        var actor = battle.Combatants.FirstOrDefault(c => c.Id == combatantId && c.IsAlive);
        if (actor is null)
            return false;

        actor.QueuedAction = action;
        actor.QueuedTargetId = targetId;
        actor.AfkTicksAtFullAtb = 0;
        return true;
    }

    /// <summary>
    /// Insere um aliado no meio de uma batalha em andamento com BTA inicial proporcional à DEX (100..300).
    /// </summary>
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
        battle.Combatants.Add(ally);
        battle.AddLog($">>> {ally.Name} entrou na batalha para ajudar!");
        return true;
    }

    /// <summary>
    /// Avança 1 tick da batalha BTA, processa ações prontas, IA básica de monstros e verifica fim de combate.
    /// Retorna os eventos de log gerados neste tick.
    /// </summary>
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

            if (combatant.Atb < StatsCalculator.AtbMax)
            {
                combatant.Atb = Math.Min(StatsCalculator.AtbMax, combatant.Atb + combatant.Derived.AtbRatePerTick);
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

        // Executa ações de todos que estão com BTA cheio (>= 1000) em ordem determinística de DEX decrescente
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
                ExecuteMonsterTurn(battle, actor, rng, tickEvents);
            }
            else if (actor.QueuedAction != BattleActionType.None)
            {
                ExecutePlayerTurn(battle, actor, rng, tickEvents);
            }

            UpdateOutcome(battle, tickEvents);
        }

        return tickEvents;
    }

    private static void ExecutePlayerTurn(BattleState battle, CombatantState actor, Random rng, List<string> tickEvents)
    {
        var action = actor.QueuedAction;
        var targetId = actor.QueuedTargetId;

        actor.QueuedAction = BattleActionType.None;
        actor.QueuedTargetId = null;
        actor.AfkTicksAtFullAtb = 0;

        switch (action)
        {
            case BattleActionType.Attack:
                actor.IsDefending = false;
                var target = ResolveTarget(battle, actor.Side == CombatantSide.Allies ? CombatantSide.Enemies : CombatantSide.Allies, targetId);
                if (target is not null)
                {
                    ApplyPhysicalAttack(battle, actor, target, rng, tickEvents);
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
                var fleeChance = Math.Clamp(0.55 + (actor.Stats.Dex * 0.01), 0.55, 0.90);
                if (rng.NextDouble() <= fleeChance)
                {
                    battle.Outcome = BattleOutcome.Fled;
                    RecordLog(battle, tickEvents, $"{actor.Name} abriu rota de fuga! O grupo escapou da batalha.");
                }
                else
                {
                    RecordLog(battle, tickEvents, $"{actor.Name} tentou fugir, mas o inimigo bloqueou a saída!");
                }
                break;
        }
    }

    private static void ExecuteMonsterTurn(BattleState battle, CombatantState monster, Random rng, List<string> tickEvents)
    {
        monster.IsDefending = false;
        var livingAllies = battle.Combatants.Where(c => c.Side == CombatantSide.Allies && c.IsAlive).ToList();
        if (livingAllies.Count == 0)
            return;

        var target = livingAllies[rng.Next(livingAllies.Count)];
        ApplyPhysicalAttack(battle, monster, target, rng, tickEvents);
        monster.Atb = 0;
    }

    private static void ApplyPhysicalAttack(
        BattleState battle,
        CombatantState attacker,
        CombatantState target,
        Random rng,
        List<string> tickEvents)
    {
        // Esquiva
        if (rng.NextDouble() < target.Derived.EvadeChance * 0.5)
        {
            RecordLog(battle, tickEvents, $"{attacker.Name} atacou {target.Name}, mas {target.Name} esquivou!");
            return;
        }

        // Dano físico inspirado em FF7 (escalando com ATK vs DEF + variância de 90%..110%)
        var baseDamage = Math.Max(2.0, (attacker.Derived.Atk * 2.1) - (target.Derived.Def * 0.85));
        var variance = 0.90 + (rng.NextDouble() * 0.20);
        var isCrit = rng.NextDouble() < attacker.Derived.CritChance;
        var damage = baseDamage * variance * (isCrit ? 1.65 : 1.0);

        if (target.IsDefending)
        {
            damage *= 0.55;
        }

        var finalDamage = Math.Max(1, (int)Math.Round(damage));
        target.Hp = Math.Max(0, target.Hp - finalDamage);

        var critTag = isCrit ? " [CRÍTICO!]" : string.Empty;
        var defTag = target.IsDefending ? " (Defendido)" : string.Empty;
        RecordLog(battle, tickEvents, $"{attacker.Name} golpeou {target.Name} causando {finalDamage} de dano{critTag}{defTag}.");

        if (!target.IsAlive)
        {
            RecordLog(battle, tickEvents, $"{target.Name} foi derrotado!");
        }
    }

    private static CombatantState? ResolveTarget(BattleState battle, CombatantSide targetSide, string? preferredId)
    {
        if (!string.IsNullOrWhiteSpace(preferredId))
        {
            var preferred = battle.Combatants.FirstOrDefault(c => c.Id == preferredId && c.Side == targetSide && c.IsAlive);
            if (preferred is not null)
                return preferred;
        }

        return battle.Combatants.FirstOrDefault(c => c.Side == targetSide && c.IsAlive);
    }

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
