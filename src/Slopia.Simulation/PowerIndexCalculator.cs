using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

public sealed record PowerIndexEvaluation(
    string SkillId,
    PowerGrade Grade,
    double RawOutputScore,
    double ConstraintDivisor,
    double EffectivePowerIndex,
    int ActiveConstraintCount,
    double CrowdControlDutyCycle,
    bool IsApproved,
    IReadOnlyList<string> Violations);

/// <summary>
/// Calculador determinístico de Índice de Poder Assimétrico.
/// Substitui o antigo nivelamento linear (-25%..+30%): NÃO achata habilidades poderosas.
/// Em vez disso, pondera impacto espacial/potência vs. custos, recargas, condições e Votos Vinculativos,
/// validando contra as faixas por Grau definidas em dados (grade_bands.json) e travas anti-stunlock.
/// </summary>
public static class PowerIndexCalculator
{
    public static PowerIndexEvaluation Evaluate(
        SpatialSkillDefinition skill,
        GradePowerBandDefinition band,
        TileMaskDefinition? mask = null)
    {
        var areaFactor = ComputeSpatialFactor(skill, mask);
        var rawOps = 0.0;
        var maxCcDurationMs = 0;

        foreach (var op in skill.Effects)
        {
            rawOps += ScoreOperation(op);
            if (op.Op == RealtimeEffectOpKind.MovementControl && op.DurationMs > maxCcDurationMs)
                maxCcDurationMs = op.DurationMs;
        }

        var rawOutput = Math.Round(rawOps * areaFactor, 2);

        // Divisor de restrição: custos reais, recarga longa, vulnerabilidade de cast, condições e Votos permitem
        // que poderes fiéis aos animes atinjam escalas massivas mantendo contrajogo e custo proporcionais.
        var cooldownFactor = Math.Pow(Math.Max(500, skill.CooldownMs) / 2000.0, 0.38);
        var castVulnerabilityBonus = skill.CastTimeMs > 0 ? (skill.CastTimeMs / 2500.0) * 0.35 : 0.0;
        var impactDelayCounterplayBonus = skill.ImpactDelayMs > 0 ? (skill.ImpactDelayMs / 2000.0) * 0.35 : 0.0;
        var resourceFactor = skill.ResourceCost / 80.0 * 0.30;
        var hpSacrificeFactor = skill.HpPercentCost * 2.40;
        var conditionsFactor = skill.Conditions.Sum(ScoreCondition);
        var vowFactor = skill.BindingVow is not null
            ? 0.35 + Math.Clamp(skill.BindingVow.SelfPenaltySeverity, 0.0, 1.5) * 0.65
            : 0.0;

        var constraintDivisor = Math.Round(
            Math.Max(0.65, cooldownFactor + castVulnerabilityBonus + impactDelayCounterplayBonus + resourceFactor + hpSacrificeFactor + conditionsFactor + vowFactor),
            3);

        var effectiveIndex = Math.Round(rawOutput / constraintDivisor, 2);

        var activeConstraints = skill.Conditions.Count(c => c.Kind != ActivationConditionKind.None)
            + (skill.BindingVow is not null ? 1 : 0)
            + (skill.HpPercentCost >= 0.10 ? 1 : 0)
            + (skill.CastTimeMs >= 750 ? 1 : 0)
            + (skill.ImpactDelayMs >= 500 ? 1 : 0);

        var ccDutyCycle = skill.CooldownMs > 0
            ? Math.Round((double)maxCcDurationMs / skill.CooldownMs, 3)
            : 1.0;

        var violations = new List<string>();
        if (effectiveIndex < band.MinPowerIndex)
        {
            violations.Add(
                $"EffectivePowerIndex ({effectiveIndex:F2}) abaixo do piso do grau {skill.Grade} ({band.MinPowerIndex:F2}).");
        }
        else if (effectiveIndex > band.MaxPowerIndex)
        {
            violations.Add(
                $"EffectivePowerIndex ({effectiveIndex:F2}) excede o teto do grau {skill.Grade} ({band.MaxPowerIndex:F2}); aumente o Grau, custos, recarga ou Votos/condições.");
        }

        if (activeConstraints < band.MinRequiredConstraints)
        {
            violations.Add(
                $"Grau {skill.Grade} exige ao menos {band.MinRequiredConstraints} restrição(ões)/condição(ões) ativa(s), mas a skill possui {activeConstraints}.");
        }

        if (ccDutyCycle > band.MaxCrowdControlDutyCycle)
        {
            violations.Add(
                $"CrowdControlDutyCycle ({ccDutyCycle:P1}) excede o limite anti-stunlock do grau ({band.MaxCrowdControlDutyCycle:P1}).");
        }

        return new PowerIndexEvaluation(
            skill.Id,
            skill.Grade,
            rawOutput,
            constraintDivisor,
            effectiveIndex,
            activeConstraints,
            ccDutyCycle,
            violations.Count == 0,
            violations);
    }

    private static double ComputeSpatialFactor(SpatialSkillDefinition skill, TileMaskDefinition? mask)
    {
        var rangeBonus = 1.0 + (Math.Clamp(skill.RangeSqm, 0, 18) * 0.045);
        var losBypassBonus = skill.RequiresLineOfSight ? 1.0 : 1.18;

        var shapeMult = skill.Targeting switch
        {
            SpatialTargetingMode.Self => 0.90,
            SpatialTargetingMode.TargetLock => 1.00,
            SpatialTargetingMode.LinearProjectile => 1.08,
            SpatialTargetingMode.GroundTrap => 1.05,
            SpatialTargetingMode.DirectionalMask or SpatialTargetingMode.CenteredMask or SpatialTargetingMode.CrosshairTileMask =>
                1.0 + (Math.Sqrt(mask is not null ? TileMaskGeometry.CountActiveCells(mask) : 4) * 0.28),
            SpatialTargetingMode.SpatialDomain =>
                1.85 + (Math.Clamp(skill.RangeSqm, 2, 10) * 0.22),
            _ => 1.0
        };

        return rangeBonus * losBypassBonus * shapeMult;
    }

    private static double ScoreOperation(RealtimeEffectOperation op)
    {
        var sureHitMult = op.SureHitInsideDomain ? 1.35 : 1.0;
        var baseVal = op.Op switch
        {
            RealtimeEffectOpKind.DirectDamage => 24.0 * Math.Max(0.1, op.PotencyMultiplier),
            RealtimeEffectOpKind.PeriodicDamage =>
                16.0 * Math.Max(0.1, op.PotencyMultiplier) * Math.Max(1.0, op.DurationMs / Math.Max(250.0, op.TickIntervalMs)),
            RealtimeEffectOpKind.DirectHeal => 22.0 * Math.Max(0.1, op.PotencyMultiplier),
            RealtimeEffectOpKind.ShieldBarrier => 20.0 * Math.Max(0.1, op.PotencyMultiplier),
            RealtimeEffectOpKind.ResourceDelta => 12.0 * Math.Max(0.1, op.PotencyMultiplier),
            RealtimeEffectOpKind.MovementControl => 18.0 + (op.DurationMs / 100.0),
            RealtimeEffectOpKind.Displacement => 14.0 + (Math.Abs(op.DisplacementSqm) * 4.5),
            RealtimeEffectOpKind.ParryWindow => 26.0 * Math.Max(0.5, op.PotencyMultiplier),
            RealtimeEffectOpKind.ApplyMark => 12.0 + (op.DurationMs / 1000.0),
            RealtimeEffectOpKind.ConsumeMark => 30.0 * Math.Max(0.2, op.PotencyMultiplier),
            RealtimeEffectOpKind.SpawnTemporaryWall => 20.0 + (op.DurationMs / 500.0),
            RealtimeEffectOpKind.SpawnGroundTrap => 22.0 * Math.Max(0.5, op.PotencyMultiplier),
            RealtimeEffectOpKind.SummonEntity => 38.0 * Math.Max(0.5, op.PotencyMultiplier),
            RealtimeEffectOpKind.ExpandSpatialDomain =>
                95.0 * Math.Max(0.5, op.PotencyMultiplier) * (1.0 + (op.DurationMs / 12000.0) * 0.45),
            RealtimeEffectOpKind.SpeedModifier =>
                (14.0 + Math.Abs(op.PotencyMultiplier - 1.0) * 28.0) * (1.0 + (op.DurationMs / 4000.0) * 0.5),
            _ => 15.0
        };

        return baseVal * sureHitMult;
    }

    private static double ScoreCondition(ActivationConditionSpec cond) => cond.Kind switch
    {
        ActivationConditionKind.None => 0.0,
        ActivationConditionKind.SelfHpBelowPercent => 0.25 + ((1.0 - Math.Clamp(cond.ThresholdValue, 0.1, 0.9)) * 0.35),
        ActivationConditionKind.TargetHpBelowPercent => 0.18,
        ActivationConditionKind.RequiresActiveMark => 0.22,
        ActivationConditionKind.RequiresResourceAbovePercent => 0.15,
        ActivationConditionKind.RequiresStationaryCharge => 0.32,
        ActivationConditionKind.RequiresActiveBindingVow => 0.35,
        ActivationConditionKind.RequiresParrySuccess => 0.40,
        ActivationConditionKind.InsideOwnDomain => 0.28,
        _ => 0.15
    };
}
