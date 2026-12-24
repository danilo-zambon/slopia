using Slopia.Content;
using Slopia.Simulation;

namespace ApprovalStudio;

public sealed record BundleApprovalReport(
    bool IsApproved,
    IReadOnlyList<ContentValidationError> SchemaErrors,
    IReadOnlyList<IpLeakFinding> IpLeaks,
    IReadOnlyList<PowerIndexEvaluation> PowerEvaluations);

/// <summary>
/// Portão determinístico do Software Privado de Aprovação:
/// 1) Validação estrita de Schema + Glossário i18n
/// 2) Scanner Anti-IP (zero nomes de obras, personagens, técnicas ou termos do Tibia)
/// 3) Calculador de Índice de Poder Assimétrico contra faixas por Grau definidas em dados
/// 4) Compilação de Content Bundle (.pak) assinado por SHA-256 para hot-reload no servidor.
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
            payload.Monsters);

        var ipLeaks = IpLeakScanner.ScanPayload(payload);

        var bandsByGrade = payload.GradeBands.ToDictionary(b => b.Grade);
        var masksById = payload.TileMasks.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var powerEvals = new List<PowerIndexEvaluation>(payload.Skills.Count);

        foreach (var skill in payload.Skills)
        {
            if (!bandsByGrade.TryGetValue(skill.Grade, out var band))
                continue;

            TileMaskDefinition? mask = null;
            if (!string.IsNullOrWhiteSpace(skill.TileMaskId))
                masksById.TryGetValue(skill.TileMaskId, out mask);

            powerEvals.Add(PowerIndexCalculator.Evaluate(skill, band, mask));
        }

        var approved = schemaErrors.Count == 0
            && ipLeaks.Count == 0
            && powerEvals.All(e => e.IsApproved);

        return new BundleApprovalReport(approved, schemaErrors, ipLeaks, powerEvals);
    }

    public static (byte[] PakBytes, string Sha256Hex, BundleApprovalReport Report) ApproveAndCompile(PackedBundlePayload payload)
    {
        var report = AuditPayload(payload);
        if (!report.IsApproved)
            throw new InvalidOperationException("Pacote reprovado pelo portão do Approval Studio.");

        var (pakBytes, sha256) = ContentBundleCompiler.CompileBundleBytes(payload);
        return (pakBytes, sha256, report);
    }
}
