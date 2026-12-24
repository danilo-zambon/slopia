using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation;

public enum ConflictResolutionOutcome : byte
{
    AttackProceedsNormally = 0,
    BlockedBySpatialBarrier = 1,
    IgnoredByIntangibilityOrPermeation = 2,
    BarrierOrIntangibilityBypassed = 3,
    CancelledAndRewoundByCausalZero = 4,
    DomainShatteredByNullification = 5,
    NullificationAbsorbedOnlyProjectile = 6
}

/// <summary>
/// Motor determinístico de resolução de prioridades entre mecânicas conflitantes (Barreira vs Penetração,
/// Anulação vs Domínio, Sure-Hit vs Intangibilidade/Permeação, Parada de Tempo vs Resistência Temporal, Reversão Causal).
/// 100% orientado por ResolutionPriorityTableDefinition em dados.
/// </summary>
public static class ResolutionPriorityEngine
{
    public static ConflictResolutionOutcome ResolveHitConflict(
        ResolutionPriorityTableDefinition table,
        bool attackerHasDomainSureHit,
        bool attackerHasDefenseOrSoulPenetration,
        IReadOnlyList<string>? attackerPerceptionCuttableTags,
        string targetDefenseMaterialTag,
        bool defenderHasCausalZeroReady,
        bool defenderHasSpatialBarrier,
        bool defenderHasElementalIntangibility,
        bool defenderIsPermeatingSolid,
        bool attackMatchesDefenderFixedWeakness,
        DamageLayerKind attackLayer)
    {
        // 1. Tier 100 — Reversão Causal (Anular Ação) vence exceto Sure-Hit de refinamento superior já validado a montante
        if (defenderHasCausalZeroReady && !attackerHasDomainSureHit && table.CausalZeroTier > table.SureHitAndConceptualPenetrationTier)
            return ConflictResolutionOutcome.CancelledAndRewoundByCausalZero;

        // 2. Fraqueza fixa elemental/material desliga intangibilidade imediatamente
        if (defenderHasElementalIntangibility && attackMatchesDefenderFixedWeakness)
            return ConflictResolutionOutcome.BarrierOrIntangibilityBypassed;

        // 3. Tier 70 vs Tier 65 — Sure-Hit de Domínio (sem clash) atravessa Barreira Espacial, Intangibilidade e Permeação
        if (attackerHasDomainSureHit && table.SureHitAndConceptualPenetrationTier >= table.BarrierAndIntangibilityTier)
        {
            if (defenderHasSpatialBarrier || defenderHasElementalIntangibility || defenderIsPermeatingSolid)
                return ConflictResolutionOutcome.BarrierOrIntangibilityBypassed;
            return ConflictResolutionOutcome.AttackProceedsNormally;
        }

        // 4. Corte pela Percepção: se a defesa do alvo pertence ao conjunto cortável pela regra da skill, ignora armadura/escudo convencional
        var perceptionMatches = attackerPerceptionCuttableTags is { Count: > 0 } &&
            attackerPerceptionCuttableTags.Any(t => string.Equals(t, targetDefenseMaterialTag, StringComparison.OrdinalIgnoreCase));

        // 5. Penetração de Defesa/Alma (Haki / Alma) ou Camada Conceitual
        var hasConceptualOrSoulBypass = attackerHasDefenseOrSoulPenetration ||
            attackLayer is DamageLayerKind.AstralSoul or DamageLayerKind.Conceptual;

        if (defenderIsPermeatingSolid)
        {
            return attackLayer is DamageLayerKind.AstralSoul or DamageLayerKind.Conceptual
                ? ConflictResolutionOutcome.BarrierOrIntangibilityBypassed
                : ConflictResolutionOutcome.IgnoredByIntangibilityOrPermeation;
        }

        if (defenderHasSpatialBarrier)
        {
            return attackLayer == DamageLayerKind.Conceptual || (attackerHasDefenseOrSoulPenetration && perceptionMatches)
                ? ConflictResolutionOutcome.BarrierOrIntangibilityBypassed
                : ConflictResolutionOutcome.BlockedBySpatialBarrier;
        }

        if (defenderHasElementalIntangibility)
        {
            return hasConceptualOrSoulBypass || perceptionMatches
                ? ConflictResolutionOutcome.BarrierOrIntangibilityBypassed
                : ConflictResolutionOutcome.IgnoredByIntangibilityOrPermeation;
        }

        return perceptionMatches || hasConceptualOrSoulBypass
            ? ConflictResolutionOutcome.BarrierOrIntangibilityBypassed
            : ConflictResolutionOutcome.AttackProceedsNormally;
    }

    public static ConflictResolutionOutcome ResolveNullifyAgainstDomain(
        ResolutionPriorityTableDefinition table,
        double nullifyScore,
        double domainRefinementScore,
        bool hitDomainOwnerDirectly)
    {
        if (table.DomainAndAreaLawTier <= 0)
            return ConflictResolutionOutcome.NullificationAbsorbedOnlyProjectile;

        if (hitDomainOwnerDirectly || nullifyScore >= domainRefinementScore)
            return ConflictResolutionOutcome.DomainShatteredByNullification;

        return ConflictResolutionOutcome.NullificationAbsorbedOnlyProjectile;
    }

    public static int ComputeEffectiveDurationForContext(
        int baseDurationMs,
        CombatContextKind context,
        ComposablePieceKind pieceKind,
        ContextPoliciesCatalogDefinition policies)
    {
        if (baseDurationMs <= 0 || context == CombatContextKind.PveNormal)
            return Math.Max(0, baseDurationMs);

        return pieceKind switch
        {
            ComposablePieceKind.S01_TemporalClockAndRewind => context == CombatContextKind.Pvp
                ? Math.Min(baseDurationMs, policies.PvpTimeBubbleMaxMs)
                : Math.Min(baseDurationMs, policies.BossTimeDilationMaxMs),

            ComposablePieceKind.P07_LoadoutFormAndBodyOverride or ComposablePieceKind.P11_ControllerOverrideAndFormChain =>
                context == CombatContextKind.Pvp
                    ? Math.Min(baseDurationMs, policies.PvpForcedControlOrTransformMaxMs)
                    : Math.Min(baseDurationMs, 2000),

            ComposablePieceKind.S02_TopologicalLinkAndPocket =>
                context == CombatContextKind.Pvp
                    ? Math.Min(baseDurationMs, policies.PvpCaptureOrPocketMaxMs)
                    : Math.Min(baseDurationMs, 2000),

            ComposablePieceKind.S03_PerObserverPerceptualFilter =>
                context == CombatContextKind.Pvp
                    ? Math.Min(baseDurationMs, policies.PvpSensoryOrIllusionMaxMs)
                    : Math.Min(baseDurationMs, 4000),

            ComposablePieceKind.P09_SkillSlotMutatorAndComboFusion =>
                context == CombatContextKind.Pvp
                    ? Math.Min(baseDurationMs, policies.PvpSkillStealBlockMaxMs)
                    : baseDurationMs,

            _ => baseDurationMs
        };
    }
}
