using Slopia.Content;
using Slopia.Simulation;

namespace ApprovalStudio;

public sealed record BundleApprovalReport(
    bool IsApproved,
    IReadOnlyList<ContentValidationError> SchemaErrors,
    IReadOnlyList<IpLeakFinding> IpLeaks,
    IReadOnlyList<PowerIndexEvaluation> PowerEvaluations,
    IReadOnlyList<SkillSimulationResult> SimulationResults);

/// <summary>
/// Portão determinístico de 4 Etapas do Software Privado de Aprovação:
/// 1) Validação estrita de Schema + Glossário i18n
/// 2) Scanner Anti-IP (zero nomes de obras, personagens, técnicas ou termos do Tibia)
/// 3) Calculador de Índice de Poder Assimétrico contra faixas por Grau definidas em dados
/// 4) Simulador Headless 20 Hz em Tempo Real (garantindo execução real sem crash nem stun-lock infinito).
/// </summary>
public static class ApprovalPipeline
{
    public static BundleApprovalReport AuditPayload(PackedBundlePayload payload)
    {
        var glossary = new GlossaryCatalog(payload.Locale, payload.Glossary);
        var schemaErrors = ContentSchemaValidator.ValidateAll(
            glossary,
            payload.GradeBands,
            payload.ExhaustGroups,
            payload.TileMasks,
            payload.PowerSources,
            payload.Skills,
            payload.Monsters,
            payload.InnateFragments,
            payload.ConstellationNodes,
            payload.PhenomenonResonances,
            payload.Items,
            payload.HuntZones,
            payload.TerrainMovementRules,
            payload.CombatRules,
            payload.PvpRules,
            payload.ResolutionPriorities,
            payload.SafetyLimits,
            payload.ContextPolicies,
            payload.TerrainReactions,
            payload.Vocations,
            payload.Individualities,
            payload.TreeVariants,
            payload.TreeRules);

        var allErrors = new List<ContentValidationError>(schemaErrors);
        if (payload.TreeVariants is { Count: > 0 })
        {
            var allBridges = payload.TreeVariants.SelectMany(v => v.Bridges).ToList();
            var cycleCheck = SixPathTreeEngine.DetectBridgeCycles(allBridges);
            if (cycleCheck.HasCycle)
            {
                allErrors.Add(new ContentValidationError(
                    "bridge_nodes",
                    cycleCheck.CyclePaths[0][0],
                    $"Ciclo infinito global detectado entre pontes: {string.Join(" -> ", cycleCheck.CyclePaths[0])}"));
            }
        }

        var ipLeaks = IpLeakScanner.ScanPayload(payload);

        var bandsByGrade = payload.GradeBands.ToDictionary(b => b.Grade);
        var masksById = payload.TileMasks.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var powerEvals = new List<PowerIndexEvaluation>(payload.Skills.Count);
        var simResults = new List<SkillSimulationResult>(payload.Skills.Count);

        foreach (var skill in payload.Skills)
        {
            if (bandsByGrade.TryGetValue(skill.Grade, out var band))
            {
                TileMaskDefinition? mask = null;
                if (!string.IsNullOrWhiteSpace(skill.TileMaskId))
                    masksById.TryGetValue(skill.TileMaskId, out mask);

                powerEvals.Add(PowerIndexCalculator.Evaluate(skill, band, mask));
            }

            simResults.Add(HeadlessCombatSimulator.SimulateSkill(skill, masksById));
        }

        var approved = allErrors.Count == 0
            && ipLeaks.Count == 0
            && powerEvals.All(e => e.IsApproved)
            && simResults.All(s => s.Passed);

        return new BundleApprovalReport(approved, allErrors, ipLeaks, powerEvals, simResults);
    }

    public static (byte[] PakBytes, string Sha256Hex, BundleApprovalReport Report) ApproveAndCompile(PackedBundlePayload payload)
    {
        var report = AuditPayload(payload);
        if (!report.IsApproved)
            throw new InvalidOperationException("Pacote reprovado pelo portão de 4 etapas do Approval Studio.");

        var (pakBytes, sha256) = ContentBundleCompiler.CompileBundleBytes(payload);
        return (pakBytes, sha256, report);
    }
}
