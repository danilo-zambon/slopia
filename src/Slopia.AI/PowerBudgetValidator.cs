using Slopia.Core.Effects;

namespace Slopia.AI;

public sealed record ValidatedSkillResult(
    SkillDefinition Skill,
    bool WasClamped,
    double OriginalScore,
    double FinalScore,
    List<string> Notes);

/// <summary>
/// Validador determinístico & Power Budget Gate para toda SkillDefinition vinda da IA local.
/// Garante que nenhuma habilidade gerada por LLM quebre o balanceamento ou viole a Effect DSL.
/// </summary>
public static class PowerBudgetValidator
{
    public static double MaxBudgetForLevel(int level, double tierOrRarityMultiplier = 1.0)
    {
        var lvl = Math.Clamp(level, 1, 100);
        // Nível 1: ~32 pts | Nível 20: ~46 pts | Nível 60: ~76 pts | Nível 100: ~106 pts
        var baseBudget = 32.0 + ((lvl - 1) * 0.75);
        return baseBudget * Math.Clamp(tierOrRarityMultiplier, 0.8, 1.65);
    }

    public static double CalculatePowerScore(SkillDefinition skill)
    {
        var targetMult = skill.Target switch
        {
            SkillTarget.AllEnemies => 1.75,
            SkillTarget.AllAllies => 1.65,
            SkillTarget.SingleAlly => 1.05,
            SkillTarget.Self => 0.95,
            _ => 1.0
        };

        var sum = 0.0;
        foreach (var op in skill.Effects)
        {
            sum += ScoreOperation(op);
        }

        if (skill.Kind == SkillKind.Passive)
            return sum * 1.15;

        return sum * targetMult;
    }

    public static ValidatedSkillResult ValidateAndNormalize(
        SkillDefinition raw,
        int level,
        double tierOrRarityMultiplier = 1.0)
    {
        var notes = new List<string>();
        var wasClamped = false;

        var safeId = SanitizeSlug(raw.Id, $"ai_skill_{Guid.NewGuid():N}"[..16]);
        var safeName = ClampText(raw.Name, 44, "Habilidade Arcana");
        var safeDesc = ClampText(raw.Description, 210, "Técnica moldada pelas energias de Slopia.");

        var isPassive = raw.Kind == SkillKind.Passive;
        var safeTarget = isPassive ? SkillTarget.Self : raw.Target;

        // 1. Limita a no máximo 3 operações válidas e clamp individual de cada parâmetro
        var rawEffects = raw.Effects.Take(3).ToList();
        if (raw.Effects.Count > 3)
        {
            wasClamped = true;
            notes.Add("Excesso de operações reduzido para máximo de 3.");
        }

        var sanitizedEffects = new List<EffectOperation>();
        foreach (var op in rawEffects)
        {
            var clamped = ClampOperation(op, isPassive, ref wasClamped, notes);
            if (clamped is not null)
                sanitizedEffects.Add(clamped);
        }

        if (sanitizedEffects.Count == 0)
        {
            wasClamped = true;
            notes.Add("Nenhuma operação válida encontrada; aplicado ataque físico padrão.");
            sanitizedEffects.Add(isPassive
                ? new EffectOperation
                {
                    Op = EffectOp.PassiveTrigger,
                    TriggerEvent = PassiveTriggerEvent.OnHit,
                    Chance = 0.25,
                    TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 100 }]
                }
                : new EffectOperation
                {
                    Op = EffectOp.Damage,
                    ScalingStat = StatKind.Str,
                    Multiplier = 1.25,
                    DamageType = DamageType.Physical,
                    Element = raw.Element
                });
        }

        var candidate = new SkillDefinition
        {
            Id = safeId,
            Name = safeName,
            Description = safeDesc,
            Kind = raw.Kind,
            Target = safeTarget,
            Element = raw.Element,
            MpCost = isPassive ? 0 : Math.Clamp(raw.MpCost, 6, 80),
            AtbCost = isPassive ? 0 : 1000,
            Effects = sanitizedEffects,
            Tags = raw.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Take(4).ToList()
        };

        var originalScore = CalculatePowerScore(candidate);
        var maxBudget = MaxBudgetForLevel(level, tierOrRarityMultiplier);

        // 2. Se exceder o orçamento de poder, normaliza multiplicadores proporcionalmente
        //    e, se ainda exceder, remove efeitos secundários extras / reduz AoE até respeitar o orçamento!
        if (originalScore > maxBudget && originalScore > 0)
        {
            var scale = Math.Clamp(maxBudget / originalScore, 0.35, 0.98);
            var scaledEffects = candidate.Effects.Select(e => ScaleOperation(e, scale)).ToList();
            wasClamped = true;
            notes.Add($"PowerScore ({originalScore:F1}) excedeu MaxBudget ({maxBudget:F1}); normalizado por fator {scale:F2}.");

            var minMp = isPassive ? 0 : Math.Clamp((int)Math.Round(maxBudget * 0.38), 8, 75);
            candidate = new SkillDefinition
            {
                Id = candidate.Id,
                Name = candidate.Name,
                Description = candidate.Description,
                Kind = candidate.Kind,
                Target = candidate.Target,
                Element = candidate.Element,
                MpCost = isPassive ? 0 : Math.Max(candidate.MpCost, minMp),
                AtbCost = candidate.AtbCost,
                Effects = scaledEffects,
                Tags = candidate.Tags
            };

            // Remove efeitos secundários excedentes se ainda estourar o orçamento
            while (CalculatePowerScore(candidate) > maxBudget * 1.10 && candidate.Effects.Count > 1)
            {
                candidate.Effects.RemoveAt(candidate.Effects.Count - 1);
                notes.Add("Efeito secundário removido para cumprir o Power Budget.");
            }

            // Se ainda exceder (ex: AoE em nível muito baixo), reduz alvo em área para alvo único
            if (!isPassive && CalculatePowerScore(candidate) > maxBudget * 1.10 && candidate.Target == SkillTarget.AllEnemies)
            {
                candidate = new SkillDefinition
                {
                    Id = candidate.Id,
                    Name = candidate.Name,
                    Description = candidate.Description,
                    Kind = candidate.Kind,
                    Target = SkillTarget.SingleEnemy,
                    Element = candidate.Element,
                    MpCost = candidate.MpCost,
                    AtbCost = candidate.AtbCost,
                    Effects = candidate.Effects,
                    Tags = candidate.Tags
                };
                notes.Add("Alvo reduzido de AllEnemies para SingleEnemy para respeitar o Power Budget.");
            }
        }

        var finalScore = CalculatePowerScore(candidate);
        return new ValidatedSkillResult(candidate, wasClamped, originalScore, finalScore, notes);
    }

    private static EffectOperation? ClampOperation(
        EffectOperation op,
        bool isPassiveSkill,
        ref bool wasClamped,
        List<string> notes)
    {
        if (op.Op == EffectOp.PassiveTrigger)
        {
            if (!isPassiveSkill)
            {
                wasClamped = true;
                notes.Add("PassiveTrigger removido de habilidade ativa.");
                return null;
            }

            var subList = new List<EffectOperation>();
            foreach (var sub in (op.TriggeredEffects ?? []).Where(s => s.Op != EffectOp.PassiveTrigger).Take(2))
            {
                subList.Add(ClampAtomicOp(sub, ref wasClamped));
            }

            if (subList.Count == 0)
                return null;

            var maxChance = op.TriggerEvent == PassiveTriggerEvent.OnHit ? 0.45 : 1.0;
            var clampedChance = Math.Clamp(op.Chance, 0.15, maxChance);
            if (Math.Abs(clampedChance - op.Chance) > 0.001)
                wasClamped = true;

            return new EffectOperation
            {
                Op = EffectOp.PassiveTrigger,
                TriggerEvent = op.TriggerEvent,
                Chance = clampedChance,
                TriggeredEffects = subList
            };
        }

        if (isPassiveSkill)
        {
            // Envolve operação solta em OnHit passivo se a IA esqueceu o wrapper PassiveTrigger
            wasClamped = true;
            notes.Add("Operação passiva encapsulada em PassiveTrigger (OnHit 25%).");
            return new EffectOperation
            {
                Op = EffectOp.PassiveTrigger,
                TriggerEvent = PassiveTriggerEvent.OnHit,
                Chance = 0.25,
                TriggeredEffects = [ClampAtomicOp(op, ref wasClamped)]
            };
        }

        return ClampAtomicOp(op, ref wasClamped);
    }

    private static EffectOperation ClampAtomicOp(EffectOperation op, ref bool wasClamped)
    {
        var mult = Math.Clamp(op.Multiplier, 0.45, 2.60);
        var pct = op.Op == EffectOp.StatMod
            ? Math.Clamp(op.Percent, -0.35, 0.40)
            : Math.Clamp(op.Percent, 0.0, 0.45);
        var chance = Math.Clamp(op.Chance, 0.10, 1.0);
        var dur = Math.Clamp(op.DurationTurns, 1, 4);
        var pot = Math.Clamp(op.Potency, 0.05, 0.50);
        var delta = Math.Clamp(op.Delta, -420, 420);
        var amt = Math.Clamp(op.Amount, 0, 35);
        var flat = Math.Clamp(op.Flat, 0, 220);

        // Stop/Stun não podem ter chance absurda
        if (op.Op == EffectOp.ApplyStatus && op.Status is StatusEffectKind.Stop or StatusEffectKind.Stun && chance > 0.60)
        {
            chance = 0.60;
            wasClamped = true;
        }

        if (Math.Abs(mult - op.Multiplier) > 0.001 ||
            Math.Abs(pct - op.Percent) > 0.001 ||
            Math.Abs(chance - op.Chance) > 0.001 ||
            dur != op.DurationTurns ||
            delta != op.Delta)
        {
            wasClamped = true;
        }

        List<EffectOperation>? clampedTriggered = null;
        if (op.TriggeredEffects is not null && op.Op is EffectOp.ConditionalBranch or EffectOp.DelayTrigger or EffectOp.ComboTagConsume)
        {
            clampedTriggered = [];
            foreach (var sub in op.TriggeredEffects.Where(s => s.Op != EffectOp.PassiveTrigger).Take(2))
            {
                clampedTriggered.Add(ClampAtomicOp(sub, ref wasClamped));
            }
        }

        return new EffectOperation
        {
            Op = op.Op,
            ScalingStat = op.ScalingStat,
            Multiplier = mult,
            DamageType = op.DamageType,
            Element = op.Element,
            Amount = amt,
            Percent = pct,
            Flat = flat,
            Status = op.Status,
            Chance = chance,
            DurationTurns = dur,
            Potency = pot,
            DispelKind = op.DispelKind,
            Count = Math.Clamp(op.Count, 1, 2),
            Delta = delta,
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
            HitCount = Math.Clamp(op.HitCount, 2, 4),
            ComboTag = op.ComboTag,
            Condition = op.Condition,
            Mutator = op.Mutator,
            DelayTurns = Math.Clamp(op.DelayTurns, 1, 3),
            Phenomenon = op.Phenomenon,
            WorldModKind = op.WorldModKind,
            WorldModValue = Math.Clamp(op.WorldModValue, 0.0, 50.0),
            ClassResourceAction = op.ClassResourceAction,
            ClassModeId = op.ClassModeId,
            ConvertKind = op.ConvertKind,
            KeystoneRule = op.KeystoneRule,
            TriggeredEffects = clampedTriggered
        };
    }

    private static EffectOperation ScaleOperation(EffectOperation op, double scale)
    {
        if (op.Op == EffectOp.PassiveTrigger && op.TriggeredEffects is not null)
        {
            return new EffectOperation
            {
                Op = EffectOp.PassiveTrigger,
                TriggerEvent = op.TriggerEvent,
                Chance = Math.Clamp(op.Chance * Math.Sqrt(scale), 0.12, 1.0),
                TriggeredEffects = op.TriggeredEffects.Select(sub => ScaleOperation(sub, scale)).ToList()
            };
        }

        return new EffectOperation
        {
            Op = op.Op,
            ScalingStat = op.ScalingStat,
            Multiplier = Math.Max(0.55, Math.Round(op.Multiplier * scale, 2)),
            DamageType = op.DamageType,
            Element = op.Element,
            Amount = op.Amount > 0 ? Math.Max(3, (int)Math.Round(op.Amount * scale)) : 0,
            Percent = Math.Round(op.Percent * scale, 2),
            Flat = op.Flat > 0 ? Math.Max(15, (int)Math.Round(op.Flat * scale)) : 0,
            Status = op.Status,
            Chance = Math.Clamp(Math.Round(op.Chance * Math.Sqrt(scale), 2), 0.15, 1.0),
            DurationTurns = op.DurationTurns,
            Potency = Math.Clamp(Math.Round(op.Potency * scale, 2), 0.05, 0.50),
            DispelKind = op.DispelKind,
            Count = op.Count,
            Delta = (int)Math.Round(op.Delta * scale),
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
            WorldModValue = op.WorldModValue,
            ClassResourceAction = op.ClassResourceAction,
            ClassModeId = op.ClassModeId,
            ConvertKind = op.ConvertKind,
            KeystoneRule = op.KeystoneRule,
            TriggeredEffects = op.TriggeredEffects?.Select(sub => ScaleOperation(sub, scale)).ToList()
        };
    }

    private static double ScoreOperation(EffectOperation op) => op.Op switch
    {
        EffectOp.Damage => 18.0 * op.Multiplier,
        EffectOp.Execute => (20.0 * op.Multiplier) + (18.0 * op.Percent),
        EffectOp.Heal => 16.0 * op.Multiplier,
        EffectOp.RestoreMp => Math.Max(op.Amount * 0.6, op.Percent * 40.0),
        EffectOp.ApplyStatus => StatusWeight(op.Status) * op.Chance * (0.7 + op.DurationTurns * 0.25),
        EffectOp.Dispel => 10.0 * op.Count,
        EffectOp.Lifesteal => 28.0 * op.Percent,
        EffectOp.AtbShift => Math.Abs(op.Delta) * 0.045,
        EffectOp.Shield => 12.0 * op.Multiplier,
        EffectOp.StatMod => Math.Abs(op.Percent) * 35.0 * (0.6 + op.DurationTurns * 0.2),
        EffectOp.ThreatMod => 4.0,
        EffectOp.StealSkill => 18.0 * Math.Clamp(op.Chance, 0.25, 1.0),
        EffectOp.Summon => 22.0 + (12.0 * op.Multiplier),
        EffectOp.Transform => 24.0 + (32.0 * op.Percent),
        EffectOp.GainCharge => 10.0 + (Math.Clamp(op.Amount, 1, 3) * 4.5),
        EffectOp.ConsumeCharge => 16.0 + (18.0 * op.Multiplier),
        EffectOp.DomainExpand => 26.0 + (op.DurationTurns * 4.0) + (op.Potency * 30.0),
        EffectOp.CounterStance => 18.0 + (14.0 * op.Multiplier),
        EffectOp.MarkTarget => 14.0 + (op.Potency * 28.0) + (op.DurationTurns * 2.5),
        EffectOp.CloneStrike => Math.Clamp(op.Count, 2, 4) * op.Multiplier * 13.5,
        EffectOp.BloodPact => 18.0 + (18.0 * op.Multiplier),
        EffectOp.EquivalentExchange => 22.0 + (16.0 * op.Multiplier),
        EffectOp.ChainBounce => Math.Clamp(op.Count, 2, 4) * op.Multiplier * 13.0,
        EffectOp.ManaBurn => 16.0 + (op.Amount * 0.40) + (op.Multiplier * 12.0),
        EffectOp.ReflectShield => 18.0 + (op.Percent * 30.0) + (op.DurationTurns * 3.0),
        EffectOp.ArmorBreak => 16.0 + (op.Percent * 32.0) + (op.Multiplier * 12.0),
        EffectOp.StatusDetonate => 20.0 + (op.Multiplier * 16.0),
        EffectOp.TimeRewind => 20.0 + (op.Percent * 36.0),
        EffectOp.SoulLink => 20.0 + (op.Multiplier * 15.0),
        EffectOp.GravityCrush => 20.0 + (op.Percent * 85.0),
        EffectOp.Overdrive => 20.0 + (op.Percent * 32.0),
        EffectOp.CaptureMonster => 14.0 + (Math.Clamp(op.Chance, 0.20, 1.0) * 10.0),
        EffectOp.SummonCaptured => 20.0 + (12.0 * op.Multiplier),
        EffectOp.DivineIntervention => 22.0 + (16.0 * op.Multiplier),
        EffectOp.SetTrap => 16.0 + (12.0 * op.Multiplier),
        EffectOp.DomainBreak => 18.0 + (15.0 * op.Multiplier),
        EffectOp.DelayedJudgment => 18.0 + (op.Percent * 26.0) + (op.Multiplier * 12.0),
        EffectOp.BindingVow => 20.0 + (op.DurationTurns * 4.5) + (op.Potency * 28.0),
        EffectOp.AdaptiveWheel => 20.0 + (op.DurationTurns * 4.5) + (op.Percent * 26.0),
        EffectOp.FateSwap => 18.0 + (op.Percent * 30.0),
        EffectOp.EchoLoop => 18.0 + (op.Percent * 32.0) + (op.DurationTurns * 4.0),
        EffectOp.PhaseShiftRule => 22.0 + (op.Multiplier * 16.0),
        EffectOp.MultiHit => Math.Clamp(op.HitCount, 2, 4) * op.Multiplier * 13.5,
        EffectOp.ComboTagApply => 10.0 + (op.DurationTurns * 2.0),
        EffectOp.ComboTagConsume => 16.0 + (op.Multiplier * 15.0) + ((op.TriggeredEffects?.Sum(ScoreOperation) ?? 0.0) * 0.45),
        EffectOp.ConditionalBranch => 12.0 + ((op.TriggeredEffects?.Sum(ScoreOperation) ?? 10.0) * 0.65),
        EffectOp.ClassResourceOp => 12.0 + (Math.Clamp(op.Amount, 1, 4) * 3.5),
        EffectOp.ClassModeShift => 14.0 + (op.DurationTurns * 2.5),
        EffectOp.ResourceConvert => 15.0 + (op.Percent * 24.0),
        EffectOp.DelayTrigger => 13.0 + ((op.TriggeredEffects?.Sum(ScoreOperation) ?? 12.0) * 0.70),
        EffectOp.AllyLinkBuff => 15.0 + (op.DurationTurns * 3.0),
        EffectOp.TargetDisplace => 12.0 + (Math.Abs(op.Delta) * 0.03),
        EffectOp.StealBuff => 16.0 + (Math.Clamp(op.Count, 1, 2) * 7.0),
        EffectOp.OverworldSkillMod => 10.0,
        EffectOp.PhenomenonSeed => 13.0 + (op.DurationTurns * 2.0),
        EffectOp.InnatePulse => 18.0 + (Math.Clamp(op.Amount, 1, 3) * 4.5),
        EffectOp.KeystoneRuleMod => 20.0,
        EffectOp.PassiveTrigger => op.Chance * (op.TriggeredEffects?.Sum(ScoreOperation) ?? 0.0) * 1.35,
        _ => 5.0
    };

    private static double StatusWeight(StatusEffectKind status) => status switch
    {
        StatusEffectKind.Stop => 28.0,
        StatusEffectKind.Stun => 24.0,
        StatusEffectKind.Haste => 16.0,
        StatusEffectKind.Slow => 14.0,
        StatusEffectKind.Barrier or StatusEffectKind.MBarrier => 13.0,
        StatusEffectKind.Silence => 14.0,
        StatusEffectKind.Burn or StatusEffectKind.Poison => 12.0,
        StatusEffectKind.Regen => 11.0,
        StatusEffectKind.Blind => 10.0,
        _ => 10.0
    };

    private static string SanitizeSlug(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;
        var clean = new string(raw.Trim().ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray());
        return string.IsNullOrWhiteSpace(clean) ? fallback : (clean.Length > 36 ? clean[..36] : clean);
    }

    private static string ClampText(string? raw, int maxLen, string fallback)
    {
        var clean = (raw ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        if (string.IsNullOrWhiteSpace(clean))
            return fallback;
        return clean.Length <= maxLen ? clean : clean[..maxLen];
    }
}
