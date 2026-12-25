using System.Text.Json;
using ApprovalStudio.Web.Models;
using ApprovalStudio.Web.Storage;
using Slopia.Content;
using Slopia.Contracts;

namespace ApprovalStudio.Web.Services;

public sealed record SkillFieldDiff(string Field, string Before, string After);

public sealed record SkillVersionDiffDto(
    string SkillId,
    long FromVersionId,
    int FromVersionNumber,
    long ToVersionId,
    int ToVersionNumber,
    double PowerIndexBefore,
    double PowerIndexAfter,
    SkillVisualSpec VisualBefore,
    SkillVisualSpec VisualAfter,
    IReadOnlyList<SkillFieldDiff> Changes);

public sealed record SkillSaveRequest(
    SpatialSkillDefinition Skill,
    Dictionary<string, string> GlossaryEntries,
    PrivateSkillReference? PrivateReference = null,
    string? Notes = null);

public sealed record SkillReviewRequest(
    ReviewStatus Decision,
    string? Notes = null);

public sealed record SkillSuggestionRequest(
    string Suggestion,
    SpatialSkillDefinition? RevisedSkill = null,
    Dictionary<string, string>? RevisedGlossaryEntries = null,
    bool UseLocalLlm = false);

public sealed record BatchNodeApprovalRequest(
    IReadOnlyList<string> NodeIds,
    string? Notes = null);

public sealed record BatchSkillApprovalRequest(
    IReadOnlyList<long> VersionIds,
    string? Notes = null);

public sealed record BatchSkillReviewRequest(
    IReadOnlyList<long> VersionIds,
    ReviewStatus Decision,
    string? Notes = null);

public sealed record BatchSkillReviewResult(
    bool Ok,
    string? Error,
    int UpdatedCount,
    IReadOnlyList<string> UpdatedSkillIds,
    IReadOnlyList<string> FailedMessages);

public sealed class StudioWorkflowService
{
    private readonly StudioStateStore _store;
    private readonly SkillInspectionService _inspector;
    private readonly PackedBundlePayload _basePayload;
    private readonly StudioWebOptions _options;

    public StudioWorkflowService(
        StudioStateStore store,
        SkillInspectionService inspector,
        PackedBundlePayload basePayload,
        StudioWebOptions options)
    {
        _store = store;
        _inspector = inspector;
        _basePayload = basePayload;
        _options = options;
    }

    public (bool Ok, string? Error, SkillInspectionDto? Updated) ReviewSkillVersion(
        string skillId,
        long versionId,
        SkillReviewRequest req,
        string reviewerUsername)
    {
        var version = _store.GetSkillVersionById(versionId);
        if (version is null || !version.SkillId.Equals(skillId, StringComparison.Ordinal))
            return (false, "Versão de skill não encontrada.", null);

        if (req.Decision is not (ReviewStatus.Approved or ReviewStatus.Rejected or ReviewStatus.Deferred or ReviewStatus.PendingReview))
            return (false, "Decisão inválida. Use Approved, Rejected, Deferred ou PendingReview.", null);

        if (req.Decision == ReviewStatus.Approved)
        {
            var inspected = _inspector.InspectSkill(skillId, versionId);
            if (inspected is null || !inspected.AutoReview.PassedAllGates)
            {
                var errs = inspected is null
                    ? "Skill inválida."
                    : string.Join("; ", inspected.AutoReview.Alerts.Where(a => a.Severity == "Error").Select(a => $"[{a.Category}] {a.Message}"));
                return (false, $"Não é possível aprovar com erros bloqueantes: {errs}", inspected);
            }
        }

        _store.UpdateSkillVersionReview(versionId, req.Decision, reviewerUsername, req.Notes);
        return (true, null, _inspector.InspectSkill(skillId, versionId));
    }

    public (bool Ok, string? Error, int ApprovedCount) BatchApproveSkills(BatchSkillApprovalRequest req, string reviewerUsername)
    {
        if (req.VersionIds is null || req.VersionIds.Count == 0)
            return (false, "Nenhuma skill informada para aprovação em lote.", 0);

        var forbidden = new List<string>();
        var versions = new List<SkillVersionRecord>();
        foreach (var vid in req.VersionIds)
        {
            var v = _store.GetSkillVersionById(vid);
            if (v is null)
                return (false, $"Versão {vid} não encontrada.", 0);

            if (SkillInspectionService.RequiresOneByOneApproval(v.ApprovalCategory))
                forbidden.Add($"{v.SkillId} ({v.ApprovalCategory})");

            versions.Add(v);
        }

        if (forbidden.Count > 0)
        {
            return (false,
                $"Aprovação em lote bloqueada: ativas, keystones, supremas, pontes e skills de item devem ser aprovadas uma a uma. Itens bloqueados: {string.Join(", ", forbidden)}.",
                0);
        }

        foreach (var v in versions)
            _store.UpdateSkillVersionReview(v.VersionId, ReviewStatus.Approved, reviewerUsername, req.Notes ?? "Aprovação em lote");

        return (true, null, versions.Count);
    }

    /// <summary>
    /// Permite aplicar decisão em massa (Aprovar, Reprovar, Adiar ou Voltar para Pendente)
    /// para múltiplas skills selecionadas pelo curador, mantendo a verificação dos 4 portões ao aprovar.
    /// </summary>
    public BatchSkillReviewResult BatchReviewSelectedSkills(BatchSkillReviewRequest req, string reviewerUsername)
    {
        if (req.VersionIds is null || req.VersionIds.Count == 0)
            return new BatchSkillReviewResult(false, "Selecione ao menos uma skill.", 0, [], []);

        if (req.Decision is not (ReviewStatus.Approved or ReviewStatus.Rejected or ReviewStatus.Deferred or ReviewStatus.PendingReview))
            return new BatchSkillReviewResult(false, "Decisão inválida. Use Approved, Rejected, Deferred ou PendingReview.", 0, [], []);

        var updatedIds = new List<string>();
        var failedMessages = new List<string>();

        foreach (var vid in req.VersionIds.Distinct())
        {
            var v = _store.GetSkillVersionById(vid);
            if (v is null)
            {
                failedMessages.Add($"Versão {vid} não encontrada.");
                continue;
            }

            if (req.Decision == ReviewStatus.Approved)
            {
                var inspected = _inspector.InspectSkill(v.SkillId, v.VersionId);
                if (inspected is null || !inspected.AutoReview.PassedAllGates)
                {
                    var errs = inspected is null
                        ? "Skill inválida."
                        : string.Join("; ", inspected.AutoReview.Alerts.Where(a => a.Severity == "Error").Select(a => $"[{a.Category}] {a.Message}"));
                    failedMessages.Add($"{v.SkillId}: {errs}");
                    continue;
                }
            }

            var defaultNote = req.Decision == ReviewStatus.PendingReview
                ? "Retornada para Pendente em lote"
                : $"Revisão em lote ({req.Decision})";
            _store.UpdateSkillVersionReview(v.VersionId, req.Decision, reviewerUsername, req.Notes ?? defaultNote);
            updatedIds.Add(v.SkillId);
        }

        if (updatedIds.Count == 0)
            return new BatchSkillReviewResult(false, string.Join(" | ", failedMessages), 0, updatedIds, failedMessages);

        return new BatchSkillReviewResult(true, failedMessages.Count > 0 ? string.Join(" | ", failedMessages) : null, updatedIds.Count, updatedIds, failedMessages);
    }

    public (bool Ok, string? Error, ConstellationNodeReviewRecord? Updated) ReviewConstellationNode(
        string nodeId,
        ReviewStatus decision,
        string reviewerUsername)
    {
        var all = _store.GetAllNodeReviews();
        var node = all.FirstOrDefault(n => n.NodeId.Equals(nodeId, StringComparison.Ordinal));
        if (node is null)
            return (false, $"Nó '{nodeId}' não encontrado.", null);

        if (decision is not (ReviewStatus.Approved or ReviewStatus.Rejected or ReviewStatus.Deferred))
            return (false, "Decisão inválida para nó da Constelação.", null);

        _store.UpdateNodeReviewStatus(nodeId, decision, reviewerUsername);
        var updated = _store.GetAllNodeReviews().First(n => n.NodeId.Equals(nodeId, StringComparison.Ordinal));
        return (true, null, updated);
    }

    public (bool Ok, string? Error, int ApprovedCount) BatchApproveNodes(BatchNodeApprovalRequest req, string reviewerUsername)
    {
        if (req.NodeIds is null || req.NodeIds.Count == 0)
            return (false, "Nenhum nó informado para aprovação em lote.", 0);

        var byId = _store.GetAllNodeReviews().ToDictionary(n => n.NodeId, StringComparer.Ordinal);
        var forbidden = new List<string>();

        foreach (var nid in req.NodeIds)
        {
            if (!byId.TryGetValue(nid, out var node))
                return (false, $"Nó '{nid}' não encontrado.", 0);

            if (SkillInspectionService.RequiresOneByOneApproval(node.ApprovalCategory))
                forbidden.Add($"{node.NodeId} ({node.ApprovalCategory})");
        }

        if (forbidden.Count > 0)
        {
            return (false,
                $"Aprovação em lote permitida apenas para passivas e modificadores simples. Nós que exigem aprovação 1-a-1: {string.Join(", ", forbidden)}.",
                0);
        }

        foreach (var nid in req.NodeIds)
            _store.UpdateNodeReviewStatus(nid, ReviewStatus.Approved, reviewerUsername);

        return (true, null, req.NodeIds.Count);
    }

    public (bool Ok, string? Error, SkillInspectionDto? Created) SaveSkillVersion(
        SkillSaveRequest req,
        string authorUsername,
        bool isCreation)
    {
        if (string.IsNullOrWhiteSpace(req.Skill.Id))
            return (false, "Id da skill é obrigatório.", null);

        var existingHistory = _store.GetSkillVersionHistory(req.Skill.Id);
        if (isCreation && existingHistory.Count > 0)
            return (false, $"Skill '{req.Skill.Id}' já existe. Use edição para criar uma nova versão.", null);

        var parentId = existingHistory.Count > 0 ? existingHistory[0].VersionId : (long?)null;
        var verdict = _inspector.EvaluateDraft(req.Skill, req.GlossaryEntries, req.PrivateReference);

        var itemSkillIds = new HashSet<string>(
            (_basePayload.Items ?? []).Where(i => !string.IsNullOrWhiteSpace(i.GrantedSkillId)).Select(i => i.GrantedSkillId!),
            StringComparer.Ordinal);
        var nodesBySkill = (_basePayload.ConstellationNodes ?? [])
            .Where(n => !string.IsNullOrWhiteSpace(n.GrantedSkillId))
            .GroupBy(n => n.GrantedSkillId!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var category = StudioStateStore.ClassifySkillCategory(req.Skill, itemSkillIds, nodesBySkill);

        // Regra inviolável: editar skill publicada (ou qualquer skill) SEMPRE cria nova versão pendente de aprovação
        var inserted = _store.InsertNewSkillVersion(
            skill: req.Skill,
            glossaryEntries: req.GlossaryEntries,
            category: category,
            powerIndex: verdict.PowerEvaluation?.EffectivePowerIndex ?? 0.0,
            isWithinBand: verdict.PowerEvaluation?.IsApproved ?? false,
            initialStatus: ReviewStatus.PendingReview,
            createdBy: authorUsername,
            parentVersionId: parentId,
            reviewNotes: req.Notes);

        if (req.PrivateReference is not null)
        {
            _store.UpsertPrivateReference(req.PrivateReference with { SkillId = req.Skill.Id });
        }

        return (true, null, _inspector.InspectSkill(req.Skill.Id, inserted.VersionId));
    }

    public async Task<(bool Ok, string? Error, SkillInspectionDto? NewVersion, SkillVersionDiffDto? Diff)> SuggestAndReformulateAsync(
        string skillId,
        long versionId,
        SkillSuggestionRequest req,
        string reviewerUsername,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Suggestion))
            return (false, "Informe uma sugestão de melhoria.", null, null);

        var current = _store.GetSkillVersionById(versionId);
        if (current is null || !current.SkillId.Equals(skillId, StringComparison.Ordinal))
            return (false, "Versão de skill não encontrada.", null, null);

        // Marca a versão atual como NeedsReformulation preservando o histórico
        _store.UpdateSkillVersionReview(versionId, ReviewStatus.NeedsReformulation, reviewerUsername, $"Sugestão enviada: {req.Suggestion}", req.Suggestion);

        var currentSkill = SkillInspectionService.DeserializeSkill(current.SkillJson);
        var currentGlossary = SkillInspectionService.DeserializeGlossary(current.GlossaryJson);
        var revisedSkill = req.RevisedSkill;
        var revisedGlossary = req.RevisedGlossaryEntries ?? new Dictionary<string, string>(currentGlossary, StringComparer.Ordinal);

        // Se o usuário pediu reformulação assistida por Ollama local e há URL configurada
        if (revisedSkill is null && req.UseLocalLlm && !string.IsNullOrWhiteSpace(_options.OllamaBaseUrl))
        {
            try
            {
                using var http = new HttpClient { BaseAddress = new Uri(_options.OllamaBaseUrl), Timeout = TimeSpan.FromSeconds(45) };
                var llm = new OllamaHttpJsonClient(http, _options.OllamaModel);
                var privRef = _store.GetAllPrivateReferences().GetValueOrDefault(skillId);
                var dossier = new PrivateWorkReferenceDossier(
                    privRef?.WorkCode ?? "original",
                    1,
                    privRef?.AnimeTitle ?? "Original",
                    $"Sugestão do curador: {req.Suggestion}",
                    [new CharacterAbilityReference(privRef?.CharacterRole ?? "Principal", privRef?.Notes ?? skillId, req.Suggestion, currentSkill.Grade.ToString())]);

                var curator = new TwoPassStudioCurator(llm, maxRounds: 2);
                var outcome = await curator.DraftAndVerifySkillAsync(dossier, dossier.Abilities[0], currentSkill.Grade, _basePayload, ct);
                if (outcome.Approved && outcome.ApprovedSkill is not null)
                {
                    revisedSkill = outcome.ApprovedSkill with { Id = skillId };
                    if (outcome.ApprovedGlossaryEntries is not null)
                        revisedGlossary = outcome.ApprovedGlossaryEntries;
                }
            }
            catch
            {
                // Fallback determinístico abaixo caso Ollama local não esteja ativo
            }
        }

        // Fallback determinístico seguro para gerar nova versão revisada rastreável quando não enviada manualmente
        if (revisedSkill is null)
        {
            var newSeed = unchecked(currentSkill.Visual.Seed + 97);
            revisedSkill = currentSkill with
            {
                Visual = currentSkill.Visual with { Seed = newSeed }
            };
        }

        var verdict = _inspector.EvaluateDraft(revisedSkill, revisedGlossary, _store.GetAllPrivateReferences().GetValueOrDefault(skillId));
        var inserted = _store.InsertNewSkillVersion(
            skill: revisedSkill,
            glossaryEntries: revisedGlossary,
            category: current.ApprovalCategory,
            powerIndex: verdict.PowerEvaluation?.EffectivePowerIndex ?? current.PowerIndex,
            isWithinBand: verdict.PowerEvaluation?.IsApproved ?? false,
            initialStatus: ReviewStatus.PendingReview,
            createdBy: reviewerUsername,
            parentVersionId: current.VersionId,
            suggestionText: req.Suggestion,
            reviewNotes: $"Reformulada a partir da v{current.VersionNumber}: {req.Suggestion}");

        var diff = ComputeDiff(skillId, current.VersionId, inserted.VersionId);
        return (true, null, _inspector.InspectSkill(skillId, inserted.VersionId), diff);
    }

    public SkillVersionDiffDto? ComputeDiff(string skillId, long fromVersionId, long toVersionId)
    {
        var fromVer = _store.GetSkillVersionById(fromVersionId);
        var toVer = _store.GetSkillVersionById(toVersionId);
        if (fromVer is null || toVer is null ||
            !fromVer.SkillId.Equals(skillId, StringComparison.Ordinal) ||
            !toVer.SkillId.Equals(skillId, StringComparison.Ordinal))
            return null;

        var a = SkillInspectionService.DeserializeSkill(fromVer.SkillJson);
        var b = SkillInspectionService.DeserializeSkill(toVer.SkillJson);
        var ga = SkillInspectionService.DeserializeGlossary(fromVer.GlossaryJson);
        var gb = SkillInspectionService.DeserializeGlossary(toVer.GlossaryJson);

        var changes = new List<SkillFieldDiff>();
        void AddIfChanged(string field, string before, string after)
        {
            if (!string.Equals(before, after, StringComparison.Ordinal))
                changes.Add(new SkillFieldDiff(field, before, after));
        }

        AddIfChanged("Nome", ga.GetValueOrDefault(a.NameKey, a.NameKey), gb.GetValueOrDefault(b.NameKey, b.NameKey));
        AddIfChanged("Descrição", ga.GetValueOrDefault(a.DescriptionKey, a.DescriptionKey), gb.GetValueOrDefault(b.DescriptionKey, b.DescriptionKey));
        AddIfChanged("Fonte de Poder", a.PowerSourceId, b.PowerSourceId);
        AddIfChanged("Grau", a.Grade.ToString(), b.Grade.ToString());
        AddIfChanged("Alvo (Targeting)", a.Targeting.ToString(), b.Targeting.ToString());
        AddIfChanged("Máscara (TileMask)", a.TileMaskId ?? "-", b.TileMaskId ?? "-");
        AddIfChanged("Alcance (sqm)", a.RangeSqm.ToString(), b.RangeSqm.ToString());
        AddIfChanged("Recarga (ms)", a.CooldownMs.ToString(), b.CooldownMs.ToString());
        AddIfChanged("Tempo de Conjuração (ms)", a.CastTimeMs.ToString(), b.CastTimeMs.ToString());
        AddIfChanged("Atraso de Impacto (ms)", a.ImpactDelayMs.ToString(), b.ImpactDelayMs.ToString());
        AddIfChanged("Custo de Recurso", a.ResourceCost.ToString(), b.ResourceCost.ToString());
        AddIfChanged("Custo % HP", $"{a.HpPercentCost:P1}", $"{b.HpPercentCost:P1}");
        AddIfChanged("PowerIndex", $"{fromVer.PowerIndex:F2}", $"{toVer.PowerIndex:F2}");
        AddIfChanged("Efeitos", JsonSerializer.Serialize(a.Effects, ContentBundleCompiler.JsonOptions), JsonSerializer.Serialize(b.Effects, ContentBundleCompiler.JsonOptions));
        AddIfChanged("Condições", JsonSerializer.Serialize(a.Conditions, ContentBundleCompiler.JsonOptions), JsonSerializer.Serialize(b.Conditions, ContentBundleCompiler.JsonOptions));
        AddIfChanged("Voto Vinculativo", JsonSerializer.Serialize(a.BindingVow, ContentBundleCompiler.JsonOptions), JsonSerializer.Serialize(b.BindingVow, ContentBundleCompiler.JsonOptions));
        AddIfChanged("Peças Componíveis", JsonSerializer.Serialize(a.ComposablePieces, ContentBundleCompiler.JsonOptions), JsonSerializer.Serialize(b.ComposablePieces, ContentBundleCompiler.JsonOptions));
        AddIfChanged("Visual (VFX)", JsonSerializer.Serialize(a.Visual, ContentBundleCompiler.JsonOptions), JsonSerializer.Serialize(b.Visual, ContentBundleCompiler.JsonOptions));

        return new SkillVersionDiffDto(
            SkillId: skillId,
            FromVersionId: fromVer.VersionId,
            FromVersionNumber: fromVer.VersionNumber,
            ToVersionId: toVer.VersionId,
            ToVersionNumber: toVer.VersionNumber,
            PowerIndexBefore: Math.Round(fromVer.PowerIndex, 2),
            PowerIndexAfter: Math.Round(toVer.PowerIndex, 2),
            VisualBefore: a.Visual,
            VisualAfter: b.Visual,
            Changes: changes);
    }
}
