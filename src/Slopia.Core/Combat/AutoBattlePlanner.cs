using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Core.Combat;

/// <summary>
/// Planejador tático inteligente de Combate Automático (desligado por padrão no cliente).
/// Avalia Telegraphs, triagem de cura/escudo/purificação de TODOS os aliados, gestão de Mana,
/// mecânicas exclusivas de classe (Cargas, Domínios, Invocações, Transformações, Marcas, Contra-Posturas,
/// Execuções, Cadeias) e seleção otimizada de alvos — sempre enviando intenções válidas ao servidor autoritativo.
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

        // Nunca atropela ações já enfileiradas pelo jogador!
        var currentQueueCount = self.ActionQueue?.Count ?? (self.QueuedAction != BattleActionType.None ? 1 : 0);
        if (currentQueueCount > 0)
            return null;

        var enemySide = self.Side == CombatantSide.Allies ? CombatantSide.Enemies : CombatantSide.Allies;
        var livingAllies = battle.Combatants.Where(c => c.Side == self.Side && c.IsAlive).ToList();
        var livingEnemies = battle.Combatants.Where(c => c.Side == enemySide && c.IsAlive).ToList();
        if (livingEnemies.Count == 0)
            return null;

        var affordableSkills = self.ActiveSkills.Where(s => s.MpCost <= self.Mp).ToList();
        var isSilenced = self.ActiveStatuses.Contains(StatusEffectKind.Silence);
        var usableSkills = isSilenced
            ? affordableSkills.Where(s => s.Element == ElementType.Physical).ToList()
            : affordableSkills;

        // 1. PRIORIDADE MÁXIMA: Telegraph de Chefe/Raide
        if (battle.ActiveTelegraph is { } tele && livingEnemies.Any(e => e.Id == tele.CasterId))
        {
            if (tele.Interruptible)
            {
                return new BattleActionIntent(battle.BattleId, BattleActionType.Interrupt, tele.CasterId);
            }

            // Telegraph não interrompível prestes a disparar (>= 55%): ergue escudo em grupo ou defende!
            var chargeRatio = (double)tele.ChargeTicks / Math.Max(1, tele.MaxChargeTicks);
            if (chargeRatio >= 0.55)
            {
                var teamShield = usableSkills.FirstOrDefault(s =>
                    s.Target is SkillTarget.AllAllies or SkillTarget.Self &&
                    HasAnyOp(s, EffectOp.Shield, EffectOp.CounterStance, EffectOp.ReflectShield, EffectOp.SoulLink));
                if (teamShield is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, self.Id, teamShield.Id);

                return new BattleActionIntent(battle.BattleId, BattleActionType.Defend, null);
            }
        }

        var selfHpRatio = (double)self.Hp / Math.Max(1, self.MaxHp);
        var mpRatio = (double)self.Mp / Math.Max(1, self.MaxMp);

        // 2. TRIAGEM DE SOBREVIVÊNCIA (Próprio + Aliados em perigo!)
        var woundedAllies = livingAllies
            .Select(a => (Ally: a, Ratio: (double)a.Hp / Math.Max(1, a.MaxHp)))
            .OrderBy(x => x.Ratio)
            .ToList();

        var criticalAlliesCount = woundedAllies.Count(x => x.Ratio < 0.55);
        var mostWounded = woundedAllies[0];

        if (criticalAlliesCount >= 2)
        {
            var groupHeal = PickBestSkill(usableSkills.Where(s =>
                s.Target == SkillTarget.AllAllies &&
                HasAnyOp(s, EffectOp.Heal, EffectOp.Shield, EffectOp.ConsumeCharge, EffectOp.DivineIntervention)));
            if (groupHeal is not null)
                return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, self.Id, groupHeal.Id);
        }

        if (mostWounded.Ratio < 0.45)
        {
            // Se outro aliado estiver ferido, tenta cura de aliado ou grupo; se for o próprio, aceita Self também
            var isSelfCritical = mostWounded.Ally.Id == self.Id;
            var healSkill = PickBestSkill(usableSkills.Where(s =>
                (s.Target is SkillTarget.SingleAlly or SkillTarget.AllAllies || (isSelfCritical && s.Target == SkillTarget.Self)) &&
                (HasAnyOp(s, EffectOp.Heal, EffectOp.Shield, EffectOp.TimeRewind, EffectOp.SoulLink, EffectOp.ReflectShield, EffectOp.DivineIntervention) ||
                 (s.Ops is null && s.Target is SkillTarget.Self or SkillTarget.SingleAlly or SkillTarget.AllAllies))));

            if (healSkill is not null)
                return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, mostWounded.Ally.Id, healSkill.Id);

            // Se está com pouca vida e sem cura direta, tenta dreno vital (Lifesteal) ou Defender
            if (isSelfCritical)
            {
                var lifestealSkill = PickBestSkill(usableSkills.Where(s =>
                    s.Target is SkillTarget.SingleEnemy or SkillTarget.AllEnemies &&
                    HasAnyOp(s, EffectOp.Lifesteal, EffectOp.EquivalentExchange)));
                if (lifestealSkill is not null)
                {
                    var drainTarget = ChooseSmartEnemyTarget(livingEnemies, preferredEnemyId, preferExecute: false);
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, drainTarget.Id, lifestealSkill.Id);
                }

                if (selfHpRatio < 0.35 && self.Consumables is { Count: > 0 } potList)
                {
                    var hpPot = potList.Where(c => c.RestoreHp > 0).OrderByDescending(c => c.RestoreHp).FirstOrDefault();
                    if (hpPot is not null)
                        return new BattleActionIntent(battle.BattleId, BattleActionType.UseItem, self.Id, hpPot.ItemId, ItemId: hpPot.ItemId);
                }

                if (selfHpRatio < 0.25)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.Defend, null);
            }
        }

        // 3. PURIFICAÇÃO DE DEBUFFS PERIGOSOS (Silêncio, Veneno/Queimadura em HP baixo, Lentidão)
        var debuffedAlly = livingAllies.FirstOrDefault(a =>
            a.ActiveStatuses.Any(st => st is StatusEffectKind.Silence or StatusEffectKind.Blind or StatusEffectKind.Slow or StatusEffectKind.Poison or StatusEffectKind.Burn));
        if (debuffedAlly is not null && selfHpRatio < 0.70)
        {
            var cleanse = usableSkills.FirstOrDefault(s =>
                s.Target is SkillTarget.Self or SkillTarget.SingleAlly or SkillTarget.AllAllies &&
                HasAnyOp(s, EffectOp.Dispel, EffectOp.EquivalentExchange));
            if (cleanse is not null && (cleanse.Target != SkillTarget.Self || debuffedAlly.Id == self.Id))
                return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, debuffedAlly.Id, cleanse.Id);

            if (debuffedAlly.Id == self.Id && self.Consumables is { Count: > 0 } antList)
            {
                var antidote = antList.FirstOrDefault(c => c.CleanseDebuffs);
                if (antidote is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseItem, self.Id, antidote.ItemId, ItemId: antidote.ItemId);
            }
        }

        // 4. RECUPERAÇÃO DE MANA quando MP está baixo (< 25%)
        if (mpRatio < 0.25)
        {
            var mpSkill = usableSkills.FirstOrDefault(s =>
                s.Target is SkillTarget.Self or SkillTarget.AllAllies &&
                HasAnyOp(s, EffectOp.RestoreMp));
            if (mpSkill is not null)
                return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, self.Id, mpSkill.Id);

            if (mpRatio < 0.20 && self.Consumables is { Count: > 0 } mpList)
            {
                var mpPot = mpList.Where(c => c.RestoreMp > 0).OrderByDescending(c => c.RestoreMp).FirstOrDefault();
                if (mpPot is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseItem, self.Id, mpPot.ItemId, ItemId: mpPot.ItemId);
            }
        }

        // 5. SELEÇÃO INTELIGENTE DE ALVO INIMIGO
        var totalEnemyHp = livingEnemies.Sum(e => e.Hp);
        var isToughFight = livingEnemies.Count >= 2 || totalEnemyHp > self.MaxHp * 0.9 || battle.BossState is not null;
        var smartTarget = ChooseSmartEnemyTarget(livingEnemies, preferredEnemyId, preferExecute: false);

        // 6. EXECUÇÃO OPORTUNISTA (finalizar inimigo abaixo de 38% HP para reduzir dano recebido imediatamente!)
        var executableEnemy = livingEnemies
            .Where(e => (double)e.Hp / Math.Max(1, e.MaxHp) <= 0.38)
            .OrderBy(e => e.Hp)
            .FirstOrDefault();
        if (executableEnemy is not null && mpRatio >= 0.20)
        {
            var captureSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.CaptureMonster)));
            if (captureSkill is not null && battle.BossState is null)
                return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, executableEnemy.Id, captureSkill.Id);

            var execSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.Execute)));
            if (execSkill is not null)
                return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, executableEnemy.Id, execSkill.Id);
        }

        // 7. MECÂNICAS EXCLUSIVAS DE CLASSE (Setup inteligente em lutas médias/difíceis)
        if (mpRatio >= 0.30)
        {
            // 7.0. Quebrar ou ROUBAR Domínio Inimigo com PhaseShiftRule / DomainBreak!
            if (battle.ActiveDomain is { RemainingTurns: > 0 } enemyDom && enemyDom.OwnerSide != self.Side)
            {
                var hijackSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.PhaseShiftRule, EffectOp.DomainBreak)));
                if (hijackSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, smartTarget.Id, hijackSkill.Id);
            }

            // 7.0b. Ativar Roda da Adaptação ou Eco Recursivo em lutas difíceis!
            if (isToughFight && !self.HasAdaptiveWheel)
            {
                var wheelSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.AdaptiveWheel)));
                if (wheelSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, self.Id, wheelSkill.Id);
            }
            if (isToughFight && !self.HasEchoLoop)
            {
                var echoSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.EchoLoop)));
                if (echoSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, self.Id, echoSkill.Id);
            }

            // 7.0c. Aplicar Sentença Retardada em alvos com bastante vida!
            if (!smartTarget.HasDelayedSeal && (double)smartTarget.Hp / Math.Max(1, smartTarget.MaxHp) > 0.45)
            {
                var sealSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.DelayedJudgment)));
                if (sealSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, smartTarget.Id, sealSkill.Id);
            }

            // 7a. Consumir Cargas acumuladas (>= 3 cargas -> explosão massiva!)
            if (self.ClassCharges >= 3)
            {
                var finisher = PickBestSkill(usableSkills.Where(s =>
                    s.Target is SkillTarget.SingleEnemy or SkillTarget.AllEnemies &&
                    HasAnyOp(s, EffectOp.ConsumeCharge)));
                if (finisher is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, smartTarget.Id, finisher.Id);
            }

            // 7b. Invocação (incluindo companheiros capturados / sombras extraídas!)
            var ownSummonsCount = livingAllies.Count(a => a.IsSummon);
            if (isToughFight && ownSummonsCount < 2)
            {
                var summonSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.SummonCaptured, EffectOp.Summon)));
                if (summonSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, self.Id, summonSkill.Id);
            }

            // 7b2. Armadilha Oculta (SetTrap) quando não possui armadilha ativa
            if (!self.HasActiveTrap && isToughFight)
            {
                var trapSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.SetTrap)));
                if (trapSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, self.Id, trapSkill.Id);
            }

            // 7c. Expansão de Domínio (se nenhum domínio aliado estiver ativo)
            var hasAllyDomain = battle.ActiveDomain is { RemainingTurns: > 0 } dom && dom.OwnerSide == self.Side;
            if (isToughFight && !hasAllyDomain)
            {
                var domainSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.DomainExpand)));
                if (domainSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, smartTarget.Id, domainSkill.Id);
            }

            // 7d. Transformação (em lutas difíceis/chefes quando ainda não transformado)
            if (isToughFight && string.IsNullOrWhiteSpace(self.ActiveFormName))
            {
                var transformSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.Transform)));
                if (transformSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, self.Id, transformSkill.Id);
            }

            // 7e. Marcar Alvo (se alvo principal ainda não está marcado e tem vida relevante)
            if (!smartTarget.IsMarked && (double)smartTarget.Hp / Math.Max(1, smartTarget.MaxHp) > 0.35)
            {
                var markSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.MarkTarget)));
                if (markSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, smartTarget.Id, markSkill.Id);
            }

            // 7f. Dissipar proteções inimigas (Barreira/Aceleração)
            var buffedEnemy = livingEnemies.FirstOrDefault(e =>
                e.ActiveStatuses.Any(st => st is StatusEffectKind.Barrier or StatusEffectKind.MBarrier or StatusEffectKind.Haste));
            if (buffedEnemy is not null)
            {
                var stripSkill = usableSkills.FirstOrDefault(s =>
                    s.Target is SkillTarget.SingleEnemy or SkillTarget.AllEnemies &&
                    HasAnyOp(s, EffectOp.Dispel));
                if (stripSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, buffedEnemy.Id, stripSkill.Id);
            }

            // 7g. Contra-Postura se HP < 65% e ainda não está em contra-postura
            if (!self.HasCounterStance && selfHpRatio < 0.65 && selfHpRatio >= 0.35)
            {
                var counterSkill = PickBestSkill(usableSkills.Where(s => HasAnyOp(s, EffectOp.CounterStance)));
                if (counterSkill is not null)
                    return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, self.Id, counterSkill.Id);
            }
        }

        // 8. PONTUAÇÃO DINÂMICA DE HABILIDADES OFENSIVAS (evita desperdício de MP/status e aproveita AoE/Cadeias/Cargas)
        if (mpRatio >= 0.28 && usableSkills.Count > 0)
        {
            CombatSkillSummaryDto? bestSkill = null;
            var bestScore = 0.0;

            foreach (var sk in usableSkills)
            {
                if (sk.Target is not (SkillTarget.SingleEnemy or SkillTarget.AllEnemies))
                    continue;

                // Evita BloodPact quando HP está baixo (< 45%)!
                if (HasAnyOp(sk, EffectOp.BloodPact) && selfHpRatio < 0.45)
                    continue;

                // Evita gastar ConsumeCharge com 0 cargas se existe outra opção melhor
                var score = Math.Max(20.0, sk.EstimatedPower);
                if (HasAnyOp(sk, EffectOp.ConsumeCharge))
                    score *= self.ClassCharges == 0 ? 0.35 : (1.0 + self.ClassCharges * 0.28);

                if (HasAnyOp(sk, EffectOp.GainCharge) && self.ClassCharges < 3)
                    score *= 1.25;

                if (sk.Target == SkillTarget.AllEnemies || HasAnyOp(sk, EffectOp.ChainBounce))
                    score *= livingEnemies.Count >= 2 ? (1.0 + Math.Min(3, livingEnemies.Count - 1) * 0.42) : 0.85;

                if (HasAnyOp(sk, EffectOp.CloneStrike) && smartTarget.IsMarked)
                    score *= 1.30;

                if (HasAnyOp(sk, EffectOp.StealSkill) && livingEnemies.Any(e => e.ActiveSkills.Count > 0))
                    score *= 1.15;

                if (HasAnyOp(sk, EffectOp.StatusDetonate) && smartTarget.ActiveStatuses.Any(st => st is StatusEffectKind.Burn or StatusEffectKind.Poison))
                    score *= 1.45;

                if (HasAnyOp(sk, EffectOp.ArmorBreak) && !smartTarget.IsArmorBroken)
                    score *= 1.30;

                if (HasAnyOp(sk, EffectOp.GravityCrush) && (double)smartTarget.Hp / Math.Max(1, smartTarget.MaxHp) >= 0.60)
                    score *= 1.32;

                if (HasAnyOp(sk, EffectOp.ManaBurn) && smartTarget.Mp >= 20)
                    score *= 1.22;

                // Eficiência de MP (prefere skills eficientes quando MP < 55%)
                if (mpRatio < 0.55)
                    score /= Math.Max(1.0, sk.MpCost / 12.0);

                if (score > bestScore)
                {
                    bestScore = score;
                    bestSkill = sk;
                }
            }

            if (bestSkill is not null)
                return new BattleActionIntent(battle.BattleId, BattleActionType.UseSkill, smartTarget.Id, bestSkill.Id);
        }

        // 9. Ataque básico eficiente no melhor alvo (economiza MP)
        return new BattleActionIntent(battle.BattleId, BattleActionType.Attack, smartTarget.Id);
    }

    private static CombatantSnapshotDto ChooseSmartEnemyTarget(
        List<CombatantSnapshotDto> livingEnemies,
        string? preferredEnemyId,
        bool preferExecute)
    {
        if (!string.IsNullOrWhiteSpace(preferredEnemyId))
        {
            var preferred = livingEnemies.FirstOrDefault(e => e.Id == preferredEnemyId);
            if (preferred is not null)
                return preferred;
        }

        // Prioriza inimigo marcado ou com menos HP para eliminar ameaças rapidamente
        var marked = livingEnemies.FirstOrDefault(e => e.IsMarked);
        if (marked is not null && !preferExecute)
            return marked;

        return livingEnemies.OrderBy(e => e.Hp).First();
    }

    private static bool HasAnyOp(CombatSkillSummaryDto skill, params EffectOp[] ops)
    {
        if (skill.Ops is null || skill.Ops.Count == 0)
            return false;
        foreach (var op in ops)
        {
            if (skill.Ops.Contains(op))
                return true;
        }
        return false;
    }

    private static CombatSkillSummaryDto? PickBestSkill(IEnumerable<CombatSkillSummaryDto> candidates) =>
        candidates.OrderByDescending(s => s.EstimatedPower).ThenBy(s => s.MpCost).FirstOrDefault();
}
