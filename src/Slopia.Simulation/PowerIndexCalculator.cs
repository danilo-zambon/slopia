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

        var pieceConstraintBonus = 0.0;
        var extraPieceConstraintCount = 0;
        if (skill.ComposablePieces is { Count: > 0 })
        {
            foreach (var piece in skill.ComposablePieces)
            {
                var (pScore, pConstraintBonus, pConstraintCount, pCcMs) = ScoreComposablePiece(piece);
                rawOps += pScore;
                pieceConstraintBonus += pConstraintBonus;
                extraPieceConstraintCount += pConstraintCount;
                if (pCcMs > maxCcDurationMs)
                    maxCcDurationMs = pCcMs;
            }
        }

        if (skill.Choreography is { } ch)
        {
            var (cScore, cConstraintBonus, cConstraintCount, cCcMs) = ScoreChoreography(ch, skill.CastTimeMs);
            rawOps += cScore;
            pieceConstraintBonus += cConstraintBonus;
            extraPieceConstraintCount += cConstraintCount;
            if (cCcMs > maxCcDurationMs)
                maxCcDurationMs = cCcMs;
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
            Math.Max(0.65, cooldownFactor + castVulnerabilityBonus + impactDelayCounterplayBonus + resourceFactor + hpSacrificeFactor + conditionsFactor + vowFactor + pieceConstraintBonus),
            3);

        var effectiveIndex = Math.Round(rawOutput / constraintDivisor, 2);

        var activeConstraints = skill.Conditions.Count(c => c.Kind != ActivationConditionKind.None)
            + (skill.BindingVow is not null ? 1 : 0)
            + (skill.HpPercentCost >= 0.10 ? 1 : 0)
            + (skill.CastTimeMs >= 750 ? 1 : 0)
            + (skill.ImpactDelayMs >= 500 ? 1 : 0)
            + extraPieceConstraintCount;

        var ccDutyCycle = skill.CooldownMs > 0
            ? Math.Round((double)maxCcDurationMs / skill.CooldownMs, 3)
            : 1.0;

        var violations = new List<string>();
        if (skill.Scope != SkillScope.Monster && !skill.IsUnrestrictedZeroCooldown)
        {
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

    private static (double Score, double ConstraintBonus, int ConstraintCount, int MaxCcMs) ScoreChoreography(
        SkillChoreographySpec ch,
        int castTimeMs)
    {
        var score = 0.0;
        var cBonus = 0.0;
        var cCount = 0;
        var maxCc = 0;

        if (castTimeMs > 0)
        {
            cCount++;
            cBonus += ch.CanMoveWhileChanneling ? 0.12 : 0.25;
            if (ch.InterruptibleByHardCc)
                cCount++;
        }

        if (ch.Steps is { Count: > 0 })
        {
            foreach (var st in ch.Steps)
            {
                var pulses = st.Kind switch
                {
                    ChoreographyStepKind.ContinuousGravityVortex => Math.Min(4.0, Math.Max(1.5, st.DurationMs / Math.Max(250.0, st.IntervalMs) * 0.45)),
                    ChoreographyStepKind.RapidMultiHitWeb or ChoreographyStepKind.RapidCardVolley => Math.Max(1.0, st.HitCount * 0.55),
                    ChoreographyStepKind.MovingWaveProjectile => Math.Min(3.5, Math.Max(1.5, st.DistanceSqm * 0.30)),
                    _ => 1.0
                };
                var baseStep = st.Kind switch
                {
                    ChoreographyStepKind.ToggleAsymptoticBarrier => 480.0,
                    ChoreographyStepKind.ToggleGodspeedWhirlwind => 780.0,
                    ChoreographyStepKind.ExpandAnimeDomain => 180.0,
                    ChoreographyStepKind.DomainSynergyDetonation => 420.0 + (st.PotencyMultiplier * 50.0),
                    ChoreographyStepKind.BlackFlashImpact => 440.0 + (st.PotencyMultiplier * 65.0),
                    ChoreographyStepKind.SacrificeVowTransformation => 3900.0 + (st.PotencyMultiplier * 220.0),
                    ChoreographyStepKind.MovingWaveProjectile => 65.0 + (st.PotencyMultiplier * 24.0 * pulses),
                    ChoreographyStepKind.ContinuousGravityVortex => 55.0 + (st.PotencyMultiplier * 20.0 * pulses),
                    ChoreographyStepKind.ElasticTetherAttachOrYank => 85.0 + (st.PotencyMultiplier * 28.0),
                    ChoreographyStepKind.DecoyStealthSwap => 180.0 + (st.PotencyMultiplier * 36.0),
                    ChoreographyStepKind.SkyDropStrike => 65.0 + (st.PotencyMultiplier * 24.0),
                    ChoreographyStepKind.WallSlamKnockback => 145.0 + (st.PotencyMultiplier * 45.0),
                    ChoreographyStepKind.AbsorbCurseOrb => 105.0 + (st.PotencyMultiplier * 32.0),
                    ChoreographyStepKind.ConsumeStockpileSpiralBeam => 380.0 + (st.PotencyMultiplier * 58.0),
                    ChoreographyStepKind.AdaptiveGuardianSummon => (st.AdaptiveGuardian ? 420.0 : 120.0) + (st.PotencyMultiplier * 32.0) + (Math.Min(4, st.SummonCount) * 28.0),
                    ChoreographyStepKind.SonicCommandFreeze => 115.0 + (st.PotencyMultiplier * 30.0) + (st.StunDurationMs * 0.03),
                    ChoreographyStepKind.ReflectiveWordBarrier => 165.0 + (st.PotencyMultiplier * 28.0),
                    ChoreographyStepKind.DrainAllEnergySolarBeam => 460.0 + (st.PotencyMultiplier * 65.0),
                    ChoreographyStepKind.SummonCapturedSpirit => 190.0 + (st.PotencyMultiplier * 32.0),
                    ChoreographyStepKind.DeployOrRecallCapturedArmy => 260.0 + (st.PotencyMultiplier * 40.0),
                    ChoreographyStepKind.MimicCopyOrCastSkill => 170.0 + (st.PotencyMultiplier * 36.0),
                    ChoreographyStepKind.ChainJailZetsuBind => 185.0 + (st.PotencyMultiplier * 28.0),
                    ChoreographyStepKind.JudgmentChainSentence => 210.0 + (st.PotencyMultiplier * 38.0),
                    ChoreographyStepKind.TenShadowsSummonSingle => 220.0 + (st.PotencyMultiplier * 34.0),
                    ChoreographyStepKind.TenShadowsSummonChimera => 280.0 + (st.PotencyMultiplier * 42.0),
                    ChoreographyStepKind.TenShadowsBorrowAbility => 175.0 + (st.PotencyMultiplier * 34.0),
                    ChoreographyStepKind.StationaryBladeStormZone => 165.0 + (st.PotencyMultiplier * 32.0),
                    ChoreographyStepKind.RapidPalmBarrageWithKnockback => 210.0 + (st.PotencyMultiplier * 36.0 * Math.Max(1.0, st.HitCount * 0.45)),
                    _ => 38.0 + (st.PotencyMultiplier * 16.0 * pulses)
                };
                score += baseStep;
                if (st.HealSelfPotency > 0) score += 65.0 + (st.HealSelfPotency * 30.0);
                if (st.BypassesShields) score += 60.0;
                if (st.StunDurationMs > maxCc) maxCc = st.StunDurationMs;
                if (st.WallSlamStunMs > maxCc) maxCc = st.WallSlamStunMs;
                if (st.Kind is ChoreographyStepKind.ElasticTetherAttachOrYank or ChoreographyStepKind.DecoyStealthSwap or ChoreographyStepKind.DelayedBodyExplosion or ChoreographyStepKind.RapidMultiHitWeb or ChoreographyStepKind.RapidCardVolley or ChoreographyStepKind.DirectionalSlashFan or ChoreographyStepKind.DebrisLeapSmash or ChoreographyStepKind.LightningDashPalm or ChoreographyStepKind.AbsorbCurseOrb or ChoreographyStepKind.ConsumeStockpileSpiralBeam or ChoreographyStepKind.AdaptiveGuardianSummon or ChoreographyStepKind.SonicCommandFreeze or ChoreographyStepKind.ReflectiveWordBarrier or ChoreographyStepKind.DrainAllEnergySolarBeam or ChoreographyStepKind.SummonCapturedSpirit or ChoreographyStepKind.DeployOrRecallCapturedArmy or ChoreographyStepKind.MimicCopyOrCastSkill or ChoreographyStepKind.ChainJailZetsuBind or ChoreographyStepKind.JudgmentChainSentence or ChoreographyStepKind.TenShadowsSummonSingle or ChoreographyStepKind.TenShadowsSummonChimera or ChoreographyStepKind.TenShadowsBorrowAbility or ChoreographyStepKind.StationaryBladeStormZone or ChoreographyStepKind.RapidPalmBarrageWithKnockback)
                    cCount++;
            }
        }

        if (ch.DomainBehavior is { } dom)
        {
            score += 140.0 + (dom.RadiusSqm * 16.0) + (dom.ParalyzesNonImmuneEnemies ? 95.0 : 85.0);
            cCount += 2;
            cBonus += 0.35;
        }

        if (ch.TetherBehavior is not null)
        {
            score += 45.0;
            cCount++;
        }

        if (ch.PersistentAura is { } aura)
        {
            score += 130.0 + (aura.GrantsInfinityBarrier ? 180.0 : 0.0) + (aura.GrantsWhirlwindCounter ? 320.0 : 0.0) + (aura.GrantsZoneState ? 260.0 : 0.0);
            if (aura.EnergyDrainPerSecond > 0 || aura.PostExpiryExhaustMs > 0 || aura.GrantsInfinityBarrier || aura.GrantsWhirlwindCounter || aura.GrantsZoneState)
            {
                cCount += 2;
                cBonus += 0.25;
            }
        }

        if (ch.SustainedToggle is { } tog)
        {
            if (tog.PeriodicDrainAuraRadiusSqm > 0)
                score += 180.0 + (tog.PeriodicDrainAuraRadiusSqm * 24.0) + (tog.PeriodicDrainAuraPotency * 45.0);
            if (tog.EmpowerSkillTagBonus > 0)
                score += 140.0 + (tog.EmpowerSkillTagBonus * 160.0);
            if (tog.SummonsGuardianWhileActive)
                score += 180.0;
            if (tog.GrantsAdaptationWheel)
                score += 380.0;

            var upkeepBonus =
                Math.Min(0.45, (tog.ResourceDrainPerSecond + (tog.ResourceDrainRampPerSecond * 2.0)) * 0.015) +
                Math.Min(0.55, (tog.HpDrainPerSecond + (tog.HpDrainRampPerSecond * 2.0)) * 0.025) +
                (tog.TriggerExtraResourceCost > 0 ? 0.08 : 0.0) +
                (tog.ReservedMaxHpPercent * 0.90) +
                (tog.ReservedMaxResourcePercent * 0.65);
            cBonus += upkeepBonus;
            cCount += 1;
        }

        return (score, cBonus, cCount, maxCc);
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

    private static (double RawScore, double ConstraintBonus, int ConstraintCount, int CcMs) ScoreComposablePiece(ComposableSkillPiece p)
    {
        switch (p.Kind)
        {
            case ComposablePieceKind.P01_TriggerAndGate when p.TriggerGate is { } tg:
            {
                var hasGate = tg.Trigger != SkillTriggerKind.OnManualCast
                    || tg.GazeMode != GazeConditionMode.None
                    || tg.EnvironmentRequirement != EnvironmentStateRequirement.Any
                    || tg.RequiredPartyRole != PartyRoleKind.Any
                    || (tg.WatchedTargetActions is { Count: > 0 })
                    || (tg.RequiredTargetTags is { Count: > 0 });
                return (hasGate ? 10.0 : 0.0, hasGate ? 0.28 : 0.0, hasGate ? 1 : 0, 0);
            }
            case ComposablePieceKind.P02_KinematicsAndBodyGeometry when p.Kinematics is { } k:
                return (8.0 + (k.BounceCount * 6.5) + (k.ChainCount * 7.0) + (k.ReachBonusSqm * 4.0), 0.0, 0, 0);

            case ComposablePieceKind.P03_VitalitySacrificeAndMeters when p.Vitality is { } v:
            {
                var sacBonus = v.SacrificeKind != SacrificeResourceKind.None ? 0.35 + (v.SacrificeAmount * 0.8) : 0.0;
                var backlashBonus = v.SelfBacklashMultiplier > 0 ? 0.25 + (v.SelfBacklashMultiplier * 0.3) : 0.0;
                var weaknessBonus = v.FixedWeaknessTags is { Count: > 0 } ? 0.30 : 0.0;
                var bipolarBonus = v.IsBipolarGauge ? 0.22 : 0.0;
                var cCount = (sacBonus > 0 ? 1 : 0) + (backlashBonus > 0 ? 1 : 0) + (weaknessBonus > 0 ? 1 : 0) + (bipolarBonus > 0 ? 1 : 0);
                return (22.0 * Math.Max(0.4, v.PotencyMultiplier), sacBonus + backlashBonus + weaknessBonus + bipolarBonus, cCount, 0);
            }
            case ComposablePieceKind.P04_MarkAccrualAndDelayedPayload when p.MarkAccrual is { } m:
            {
                var delayed = m.DetonationKind is MarkDetonationKind.TimedDelay or MarkDetonationKind.RemoteCommand or MarkDetonationKind.ThresholdCompoundBankruptcy or MarkDetonationKind.RepeatedFlankExecution;
                return (24.0 * Math.Max(0.5, m.DetonationPotencyMultiplier * 0.55), delayed ? 0.24 : 0.0, delayed ? 1 : 0, 0);
            }
            case ComposablePieceKind.P05_ForceGravityAndTraversal when p.ForceTraversal is { } f:
                return (20.0 + (Math.Abs(f.DistanceSqm) * 4.0), f.TargetMarkTag is not null ? 0.18 : 0.0, f.TargetMarkTag is not null ? 1 : 0, f.CrushToFloor ? Math.Min(1500, f.WallSlamStunMs) : 0);

            case ComposablePieceKind.P06_InterceptorNullifierAndAdaptation when p.Interceptor is { } ic:
            {
                var sym = ic.SymmetricAffectsCaster ? 0.32 : 0.0;
                var meterReq = !string.IsNullOrWhiteSpace(ic.RequiredMeterId) || ic.ResourceOrMeterCostPerTrigger > 0 ? 0.22 : 0.0;
                return (34.0 + (ic.PriorityTier * 0.25), sym + meterReq, (sym > 0 ? 1 : 0) + (meterReq > 0 ? 1 : 0), 0);
            }
            case ComposablePieceKind.P07_LoadoutFormAndBodyOverride when p.LoadoutOverride is { } lo:
            {
                var locked = lo.MinCastsBeforeUnlock > 0 || lo.UpkeepResourcePerSec > 0;
                return (36.0 * Math.Max(0.8, lo.AttackMultiplier), locked ? 0.25 : 0.0, locked ? 1 : 0, 0);
            }
            case ComposablePieceKind.P08_AutonomousEntityAndArmy when p.AutonomousEntity is { } ae:
            {
                var ritualOrUpkeep = ae.Archetype is AutonomousEntityArchetype.RitualSubjugationTrial or AutonomousEntityArchetype.CorpseExtractedArmy || ae.UpkeepResourcePerSec > 0;
                return (40.0 * Math.Max(0.5, ae.StatScalingRatio) * Math.Min(3.0, 0.7 + ae.BaseCount * 0.3), ritualOrUpkeep ? 0.28 : 0.0, ritualOrUpkeep ? 1 : 0, 0);
            }
            case ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion when p.SlotMutation is { } sm:
            {
                var comboReq = sm.Mode == SkillSlotMutationMode.CombinedTechniqueFusion || sm.ComboPartnerSkillId is not null;
                return (38.0 * Math.Max(0.8, sm.AllyPotencyBoostMultiplier), comboReq ? 0.35 : 0.15, comboReq ? 1 : 0, 0);
            }
            case ComposablePieceKind.P10_ServerRollContractAndRuleDomain when p.RollContractRule is { } rc:
            {
                var rngOrLaw = (rc.WeightedOutcomes is { Count: > 1 }) || rc.AreaRuleAppliesToCaster || (rc.TargetConditionChecklist is { Count: > 0 });
                return (42.0, rngOrLaw ? 0.38 : 0.15, rngOrLaw ? 1 : 0, 0);
            }
            case ComposablePieceKind.P11_ControllerOverrideAndFormChain when p.ControllerChain is { } cc:
            {
                var loss = cc.Mode == ActorControlOverrideMode.LossOfControlBerserkAi;
                var ccMs = cc.Mode is ActorControlOverrideMode.PuppeteerTarget or ActorControlOverrideMode.InvertDirectionalControls
                    ? Math.Min(2500, cc.DurationMs)
                    : 0;
                return (28.0, loss ? 0.45 : 0.15, loss ? 1 : 0, ccMs);
            }
            case ComposablePieceKind.P12_ProgressionEvolutionAndCap when p.Progression is { } pr:
            {
                var resLock = pr.PermanentMaxResourceReservation > 0 || pr.DualIgnitionOverloadRisk;
                return (24.0 * (1.0 + pr.HardBonusCap), resLock ? 0.30 : 0.12, resLock ? 1 : 0, 0);
            }
            case ComposablePieceKind.S01_TemporalClockAndRewind when p.Temporal is { } tm:
                return (78.0, 0.25, 0, tm.Mode == TemporalOperationMode.TimeStopBubble ? Math.Min(1500, tm.DurationOrLookbackMs) : 0);

            case ComposablePieceKind.S02_TopologicalLinkAndPocket when p.Topological is { } tp:
                return (36.0, 0.15, 0, tp.Mode == TopologicalLinkMode.CompressedCaptureCapsule ? Math.Min(2500, tp.DurationMs) : 0);

            case ComposablePieceKind.S03_PerObserverPerceptualFilter when p.Perceptual is { } pf:
                return (30.0, 0.12, 0, pf.Mode is PerceptualFilterMode.SensoryDeprivation or PerceptualFilterMode.SensoryIllusionProjection ? Math.Min(2500, pf.DurationMs) : 0);

            case ComposablePieceKind.S04_ReactiveAndDestructibleTerrain when p.ReactiveTerrain is { } rt:
                return (32.0, rt.AutoRegenerateMapAfterMs > 0 ? 0.10 : 0.0, 0, 0);

            default:
                return (15.0, 0.0, 0, 0);
        }
    }
}
