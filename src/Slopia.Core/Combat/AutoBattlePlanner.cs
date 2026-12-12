using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Core.Combat;

/// <summary>
/// Planejador tático determinístico de Auto-Battle (desligado por padrão no cliente).
/// Apenas escolhe uma BattleActionIntent válida e a envia ao servidor autoritativo.
/// </summary>
public static class AutoBattlePlanner
{
    public static BattleActionIntent? DecideNextAction(
        BattleSnapshotDto battle,
        string selfId,
        string? preferredEnemyId = null)
    {
        if (battle.Outcome != BattleOutcome.Ongoing)
            return null;

        var self = battle.Combatants.FirstOrDefault(c => c.Id == selfId && c.IsAlive);
        if (self is null)
            return null;

        // Só escolhe nova ação quando a fila está vazia (nunca atropela ações manuais!)
        var currentQueueCount = self.ActionQueue?.Count ?? (self.QueuedAction != BattleActionType.None ? 1 : 0);
        if (currentQueueCount > 0)
            return null;

        var enemySide = self.Side == CombatantSide.Allies ? CombatantSide.Enemies : CombatantSide.Allies;
        var livingEnemies = battle.Combatants.Where(c => c.Side == enemySide && c.IsAlive).ToList();
        if (livingEnemies.Count == 0)
            return null;

        var target = (!string.IsNullOrWhiteSpace(preferredEnemyId)
            ? livingEnemies.FirstOrDefault(e => e.Id == preferredEnemyId)
            : null) ?? livingEnemies[0];

        // 1. Prioridade máxima: interromper Telegraph de Raid/Boss!
        if (battle.ActiveTelegraph is { Interruptible: true } tele &&
            livingEnemies.Any(e => e.Id == tele.CasterId))
        {
            return new BattleActionIntent(battle.BattleId, BattleActionType.Interrupt, tele.CasterId);
        }

        // 2. Sobrevivência: HP < 35% -> usa skill de cura/escudo se disponível, senão Defender (<25%)
        var hpRatio = (double)self.Hp / Math.Max(1, self.MaxHp);
        if (hpRatio < 0.35)
        {
            var defensiveSkill = self.ActiveSkills.FirstOrDefault(s =>
                s.MpCost <= self.Mp &&
                (s.Target is SkillTarget.Self or SkillTarget.SingleAlly or SkillTarget.AllAllies));
            if (defensiveSkill is not null)
            {
                return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, self.Id, defensiveSkill.Id);
            }

            if (hpRatio < 0.25)
            {
                return new BattleActionIntent(battle.BattleId, BattleActionType.Defend, null);
            }
        }

        // 3. Uso inteligente de skill ofensiva quando MP >= 35%
        var mpRatio = (double)self.Mp / Math.Max(1, self.MaxMp);
        if (mpRatio >= 0.35)
        {
            CombatSkillSummaryDto? chosenSkill = null;
            if (livingEnemies.Count >= 2)
            {
                chosenSkill = self.ActiveSkills.FirstOrDefault(s => s.MpCost <= self.Mp && s.Target == SkillTarget.AllEnemies);
            }
            chosenSkill ??= self.ActiveSkills.FirstOrDefault(s =>
                s.MpCost <= self.Mp && s.Target is SkillTarget.SingleEnemy or SkillTarget.AllEnemies);

            if (chosenSkill is not null)
            {
                return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, target.Id, chosenSkill.Id);
            }
        }

        // 4. Ataque básico padrão
        return new BattleActionIntent(battle.BattleId, BattleActionType.Attack, target.Id);
    }
}
