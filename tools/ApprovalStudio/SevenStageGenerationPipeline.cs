using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace ApprovalStudio;

public sealed record StudioLlmProviderConfig(
    string ProviderName, // "ollama" | "gemini-openai" | "openai-compatible"
    string BaseUrl,
    string StrongModel,
    string FastModel,
    string? ApiKeyEnvVar = null,
    double StrongInputUsdPer1M = 1.25,
    double StrongOutputUsdPer1M = 10.00);

/// <summary>
/// Cliente LLM configurável (exclusivo do ApprovalStudio offline) suportando Ollama local
/// ou modelos de fronteira (ex.: Gemini 2.5 Pro / OpenAI-compatible) com estimativa de custo.
/// </summary>
public sealed class ConfigurableStudioLlmClient : IStudioJsonLlmClient
{
    private readonly HttpClient _http;
    private readonly StudioLlmProviderConfig _config;
    private readonly bool _useFastModel;

    public ConfigurableStudioLlmClient(HttpClient http, StudioLlmProviderConfig config, bool useFastModel = false)
    {
        _http = http;
        _config = config;
        _useFastModel = useFastModel;
    }

    public static double EstimateIndividualityCostUsd(StudioLlmProviderConfig config, int estimatedInputTokens = 60_000, int estimatedOutputTokens = 45_000) =>
        Math.Round(
            (estimatedInputTokens / 1_000_000.0) * config.StrongInputUsdPer1M +
            (estimatedOutputTokens / 1_000_000.0) * config.StrongOutputUsdPer1M,
            4);

    public async Task<string> CompleteJsonAsync(string systemPrompt, string userPrompt, double temperature, CancellationToken ct = default)
    {
        var model = _useFastModel ? _config.FastModel : _config.StrongModel;
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(_config.BaseUrl.TrimEnd('/') + "/"), "v1/chat/completions"));

        if (!string.IsNullOrWhiteSpace(_config.ApiKeyEnvVar))
        {
            var key = Environment.GetEnvironmentVariable(_config.ApiKeyEnvVar);
            if (!string.IsNullOrWhiteSpace(key))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }

        req.Content = JsonContent.Create(new
        {
            model,
            temperature,
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        });

        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var choices = doc.RootElement.GetProperty("choices");
        return choices.GetArrayLength() == 0
            ? string.Empty
            : choices[0].GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
    }
}

public sealed record IndividualityDraftBundle(
    IndividualityDefinition Individuality,
    IReadOnlyList<TreeVariantDefinition> Variants,
    IReadOnlyList<SpatialSkillDefinition> NewSkills,
    Dictionary<string, string> GlossaryEntries,
    string DesignNotes);

public sealed record TechnicalValidationReport(
    bool Passed,
    IReadOnlyList<ContentValidationError> SchemaErrors,
    IReadOnlyList<IpLeakFinding> IpLeaks,
    IReadOnlyList<PowerIndexEvaluation> FailedPowerEvaluations,
    IReadOnlyList<string> MissingMechanicDiagnostics,
    IReadOnlyList<string> DuplicateDiagnostics);

public sealed record FunReviewReport(
    bool Passed,
    int FunScore,
    bool ChangesHowYouPlay,
    bool CreatesDecisionTimingOrPositioning,
    bool SatisfyingVisualFeedback,
    bool CombinesWithOtherSystems,
    bool NotJustPercentageBonuses,
    IReadOnlyList<string> Findings);

public sealed record FidelityReviewReport(
    bool Passed,
    int FidelityScore,
    int UnresolvedCriticalUncertainties,
    IReadOnlyList<string> MatchedMechanics,
    IReadOnlyList<string> Findings);

public sealed record CombatAndComboSimulationReport(
    bool Passed,
    int SkillsSimulated,
    int SkillsPassed,
    int TreesAssembled,
    int TreesValid,
    int TotalBridgeCombosTested,
    int BridgeCyclesDetected,
    IReadOnlyList<string> Failures);

public sealed record RewriteAttemptRecord(
    int AttemptNumber,
    bool PassedAllGates,
    string FailedStage,
    IReadOnlyList<string> RejectionReasons);

public sealed record SevenStagePipelineOutcome(
    bool EnqueuedForHumanApproval,
    string QueueStatus, // "PendingReview" | "FailedNeedsHumanInput"
    int AttemptsUsed,
    int MaxAttempts,
    CharacterDossierSheet Dossier,
    IndividualityDraftBundle? FinalDraft,
    TechnicalValidationReport? Technical,
    FunReviewReport? Fun,
    FidelityReviewReport? Fidelity,
    CombatAndComboSimulationReport? Simulation,
    IReadOnlyList<RewriteAttemptRecord> AttemptHistory);

public interface IIndividualityDraftProvider
{
    Task<IndividualityDraftBundle> GenerateOrRewriteAsync(
        CharacterDossierSheet dossier,
        PackedBundlePayload basePayload,
        int attemptNumber,
        IReadOnlyList<string> previousRejections,
        CancellationToken ct = default);
}

/// <summary>
/// Pipeline Offline de 7 Etapas para Geração de Individualidades, Árvores (3x75 nós), Pontes e VFX:
/// 1) Ficha do personagem (poderes, regras, limites, evolução, visual, fontes e incertezas marcadas)
/// 2) Geração da individualidade, 3 variantes de 75 nós, 6-10 pontes e VFX
/// 3) Validação técnica (schema, mecânicas existentes, índice de poder, anti-IP, duplicatas)
/// 4) Revisão de Diversão (critério principal — anti "apenas +% genérico")
/// 5) Revisão de Fidelidade ao anime e ao personagem (contra a Ficha da Etapa 1)
/// 6) Simulação de combate (20 Hz) e combos de pontes em árvores reais de 6 caminhos
/// 7) Entrada na fila privada (PendingReview) — reprovadas voltam para reescrita com limite de tentativas.
/// </summary>
public static class SevenStageGenerationPipeline
{
    public const int DefaultMaxRewriteAttempts = 3;

    public static async Task<SevenStagePipelineOutcome> RunAsync(
        CharacterDossierSheet dossier,
        IIndividualityDraftProvider draftProvider,
        PackedBundlePayload basePayload,
        int maxRewriteAttempts = DefaultMaxRewriteAttempts,
        CancellationToken ct = default)
    {
        var maxAttempts = Math.Clamp(maxRewriteAttempts, 1, 5);
        var history = new List<RewriteAttemptRecord>(maxAttempts);
        var lastRejections = new List<string>();

        IndividualityDraftBundle? lastDraft = null;
        TechnicalValidationReport? lastTech = null;
        FunReviewReport? lastFun = null;
        FidelityReviewReport? lastFid = null;
        CombatAndComboSimulationReport? lastSim = null;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            // Etapa 2: Geração / Reescrita (dados JSON puros, nunca código executável)
            lastDraft = await draftProvider.GenerateOrRewriteAsync(dossier, basePayload, attempt, lastRejections, ct);

            // Etapa 3: Validação Técnica
            lastTech = EvaluateStage3Technical(lastDraft, basePayload);
            if (!lastTech.Passed)
            {
                var reasons = CollectTechnicalReasons(lastTech);
                history.Add(new RewriteAttemptRecord(attempt, false, "Stage3_TechnicalValidation", reasons));
                lastRejections = reasons;
                continue;
            }

            // Etapa 4: Revisão de Diversão (Critério Principal)
            lastFun = EvaluateStage4Fun(lastDraft);
            if (!lastFun.Passed)
            {
                var reasons = lastFun.Findings.ToList();
                history.Add(new RewriteAttemptRecord(attempt, false, "Stage4_FunReview", reasons));
                lastRejections = reasons;
                continue;
            }

            // Etapa 5: Revisão de Fidelidade
            lastFid = EvaluateStage5Fidelity(dossier, lastDraft);
            if (!lastFid.Passed)
            {
                var reasons = lastFid.Findings.ToList();
                history.Add(new RewriteAttemptRecord(attempt, false, "Stage5_FidelityReview", reasons));
                lastRejections = reasons;
                continue;
            }

            // Etapa 6: Simulação de Combate e Combos
            lastSim = EvaluateStage6Simulation(lastDraft, basePayload);
            if (!lastSim.Passed)
            {
                var reasons = lastSim.Failures.ToList();
                history.Add(new RewriteAttemptRecord(attempt, false, "Stage6_CombatAndComboSimulation", reasons));
                lastRejections = reasons;
                continue;
            }

            // Etapa 7: Aprovado em todas as etapas automáticas -> entra na fila privada como PendingReview!
            history.Add(new RewriteAttemptRecord(attempt, true, "None", []));
            return new SevenStagePipelineOutcome(
                EnqueuedForHumanApproval: true,
                QueueStatus: "PendingReview",
                AttemptsUsed: attempt,
                MaxAttempts: maxAttempts,
                Dossier: dossier,
                FinalDraft: lastDraft,
                Technical: lastTech,
                Fun: lastFun,
                Fidelity: lastFid,
                Simulation: lastSim,
                AttemptHistory: history);
        }

        return new SevenStagePipelineOutcome(
            EnqueuedForHumanApproval: false,
            QueueStatus: "FailedNeedsHumanInput",
            AttemptsUsed: maxAttempts,
            MaxAttempts: maxAttempts,
            Dossier: dossier,
            FinalDraft: lastDraft,
            Technical: lastTech,
            Fun: lastFun,
            Fidelity: lastFid,
            Simulation: lastSim,
            AttemptHistory: history);
    }

    public static TechnicalValidationReport EvaluateStage3Technical(
        IndividualityDraftBundle draft,
        PackedBundlePayload basePayload)
    {
        var mergedPayload = MergeDraftIntoPayload(draft, basePayload);
        var glossary = new GlossaryCatalog(mergedPayload.Locale, mergedPayload.Glossary);

        var schemaErrors = ContentSchemaValidator.ValidateAll(
            glossary,
            mergedPayload.GradeBands,
            mergedPayload.ExhaustGroups,
            mergedPayload.TileMasks,
            mergedPayload.PowerSources,
            mergedPayload.Skills,
            mergedPayload.Monsters,
            mergedPayload.InnateFragments,
            mergedPayload.ConstellationNodes,
            mergedPayload.PhenomenonResonances,
            mergedPayload.Items,
            mergedPayload.HuntZones,
            mergedPayload.TerrainMovementRules,
            mergedPayload.CombatRules,
            mergedPayload.PvpRules,
            mergedPayload.ResolutionPriorities,
            mergedPayload.SafetyLimits,
            mergedPayload.ContextPolicies,
            mergedPayload.TerrainReactions,
            mergedPayload.Vocations,
            mergedPayload.Individualities,
            mergedPayload.TreeVariants,
            mergedPayload.TreeRules);

        var ipLeaks = IpLeakScanner.ScanPayload(mergedPayload);

        var bandsByGrade = mergedPayload.GradeBands.ToDictionary(b => b.Grade);
        var masksById = mergedPayload.TileMasks.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var failedPower = new List<PowerIndexEvaluation>();
        var missingMechanics = new List<string>();
        var duplicates = new List<string>();

        // Assinaturas visuais e mecânicas existentes no pacote base (excluindo skills sendo reescritas)
        var newSkillIds = draft.NewSkills.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var existingVisualSigs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var existing in basePayload.Skills.Where(s => !newSkillIds.Contains(s.Id)))
        {
            var sig = VisualSignatureFingerprinter.ComputeCanonicalFingerprint(existing.Visual);
            existingVisualSigs.TryAdd(sig, existing.Id);
        }

        var draftVisualSigs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sk in draft.NewSkills)
        {
            // Diagnóstico missing_mechanic
            var hasEffect = sk.Effects.Count > 0;
            var hasPieces = sk.ComposablePieces is { Count: > 0 };
            if (!hasEffect && !hasPieces)
                missingMechanics.Add($"missing_mechanic: skill '{sk.Id}' não declara Effects nem ComposablePieces.");

            // Índice de poder
            if (bandsByGrade.TryGetValue(sk.Grade, out var band))
            {
                TileMaskDefinition? mask = sk.TileMaskId is not null && masksById.TryGetValue(sk.TileMaskId, out var m) ? m : null;
                var eval = PowerIndexCalculator.Evaluate(sk, band, mask);
                if (!eval.IsApproved)
                    failedPower.Add(eval);
            }

            // Duplicata visual
            var visSig = VisualSignatureFingerprinter.ComputeCanonicalFingerprint(sk.Visual);
            if (existingVisualSigs.TryGetValue(visSig, out var conflictId))
                duplicates.Add($"duplicate_visual: skill '{sk.Id}' repete assinatura visual exata de '{conflictId}'.");
            else if (!draftVisualSigs.Add(visSig))
                duplicates.Add($"duplicate_visual: skill '{sk.Id}' repete assinatura visual de outra skill do mesmo rascunho.");
        }

        // Verificar que as 3 variantes não são apenas os mesmos nós renomeados
        if (draft.Variants.Count > 1)
        {
            var variantFingerprints = new HashSet<string>(StringComparer.Ordinal);
            foreach (var v in draft.Variants)
            {
                var fp = $"{v.PlaystyleArchetype}|{string.Join(",", v.SignatureMarkers.OrderBy(m => m, StringComparer.Ordinal))}|{string.Join(",", v.Nodes.Where(n => n.GrantedSkillId is not null).Select(n => n.GrantedSkillId).Distinct().OrderBy(x => x, StringComparer.Ordinal))}";
                if (!variantFingerprints.Add(fp))
                    duplicates.Add($"duplicate_mechanic: variante '{v.VariantId}' possui estrutura/marcadores/skills idênticos a outra variante.");
            }
        }

        // Ciclo global de pontes
        var allBridges = (mergedPayload.TreeVariants ?? []).SelectMany(v => v.Bridges).ToList();
        var cycleCheck = SixPathTreeEngine.DetectBridgeCycles(allBridges);
        if (cycleCheck.HasCycle)
            missingMechanics.Add($"infinite_bridge_loop: ciclo detectado em pontes ({string.Join(" -> ", cycleCheck.CyclePaths[0])}).");

        var passed = schemaErrors.Count == 0
            && ipLeaks.Count == 0
            && failedPower.Count == 0
            && missingMechanics.Count == 0
            && duplicates.Count == 0;

        return new TechnicalValidationReport(passed, schemaErrors, ipLeaks, failedPower, missingMechanics, duplicates);
    }

    public static FunReviewReport EvaluateStage4Fun(IndividualityDraftBundle draft)
    {
        var findings = new List<string>();
        var score = 100;

        // 1. Muda a forma de jogar? (skills novas com geometria/condições/peças/votos ou variantes com estilos distintos)
        var distinctArchetypes = draft.Variants.Select(v => v.PlaystyleArchetype).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var skillsWithGameplayHook = draft.NewSkills.Count(s =>
            s.Conditions.Count > 0 ||
            s.BindingVow is not null ||
            s.ComposablePieces is { Count: > 0 } ||
            s.Effects.Any(e => e.Op is RealtimeEffectOpKind.ApplyMark or RealtimeEffectOpKind.ConsumeMark or RealtimeEffectOpKind.Displacement or RealtimeEffectOpKind.ParryWindow or RealtimeEffectOpKind.ExpandSpatialDomain or RealtimeEffectOpKind.SummonEntity or RealtimeEffectOpKind.SpawnGroundTrap or RealtimeEffectOpKind.SpawnTemporaryWall));

        var changesHowYouPlay = distinctArchetypes == draft.Variants.Count &&
                                (draft.NewSkills.Count == 0 || skillsWithGameplayHook >= Math.Ceiling(draft.NewSkills.Count * 0.65));
        if (!changesHowYouPlay)
        {
            score -= 25;
            findings.Add("Diversão [Muda forma de jogar]: menos de 65% das skills criam mudança real de jogabilidade (condições, marcas, deslocamento, parry, domínio ou peças combináveis).");
        }

        // 2. Cria decisão, tempo certo ou posicionamento?
        var skillsWithDecisionOrPos = draft.NewSkills.Count(s =>
            s.TileMaskId is not null ||
            s.ImpactDelayMs > 0 ||
            s.CastTimeMs > 0 ||
            s.Conditions.Count > 0 ||
            s.BindingVow is not null ||
            s.Targeting is SpatialTargetingMode.DirectionalMask or SpatialTargetingMode.CrosshairTileMask or SpatialTargetingMode.SpatialDomain or SpatialTargetingMode.GroundTrap);

        var createsDecision = draft.NewSkills.Count == 0 || skillsWithDecisionOrPos >= Math.Ceiling(draft.NewSkills.Count * 0.65);
        if (!createsDecision)
        {
            score -= 20;
            findings.Add("Diversão [Decisão/Timing/Posicionamento]: skills carecem de posicionamento espacial, janela de tempo, condição ou voto tático.");
        }

        // 3. Efeito visual satisfatório e variado?
        var distinctVfxArchetypes = draft.NewSkills.Select(s => s.Visual.Archetype).Distinct().Count();
        var satisfyingVisual = draft.NewSkills.Count <= 1 || distinctVfxArchetypes >= Math.Min(3, draft.NewSkills.Count);
        if (!satisfyingVisual)
        {
            score -= 15;
            findings.Add("Diversão [Visual]: pouca variedade de arquétipos VFX entre as skills geradas.");
        }

        // 4. Combina com algo (marcadores e pontes)?
        var allVariantsHaveBridgesAndMarkers = draft.Variants.Count > 0 && draft.Variants.All(v =>
            v.SignatureMarkers.Count >= 2 &&
            v.Bridges.Count >= 6 &&
            v.Nodes.Any(n => n.ProducedMarkers.Count > 0));
        if (!allVariantsHaveBridgesAndMarkers)
        {
            score -= 20;
            findings.Add("Diversão [Combos/Sinergia]: variantes devem produzir marcadores e oferecer ao menos 6 pontes de sinergia.");
        }

        // 5. Não é apenas mais um bônus de porcentagem?
        var totalModifiersAndKeystones = draft.Variants.Sum(v => v.Nodes.Count(n => n.Kind is SkillTreeNodeKind.Modifier or SkillTreeNodeKind.Keystone));
        var pureStatStickModOrKey = draft.Variants.Sum(v => v.Nodes.Count(n =>
            n.Kind is SkillTreeNodeKind.Modifier or SkillTreeNodeKind.Keystone &&
            string.IsNullOrWhiteSpace(n.TargetModifierTag) &&
            string.IsNullOrWhiteSpace(n.GrantedSkillId) &&
            n.ProducedMarkers.Count == 0 &&
            n.ConsumedMarkers.Count == 0 &&
            n.CooldownReductionMs == 0));

        var notJustPercent = totalModifiersAndKeystones == 0 || (double)pureStatStickModOrKey / totalModifiersAndKeystones <= 0.25;
        if (!notJustPercent)
        {
            score -= 30;
            findings.Add($"Diversão [Anti-Bônus Genérico]: {pureStatStickModOrKey}/{totalModifiersAndKeystones} modificadores/keystones são apenas bônus numéricos sem mecânica, marcador ou gatilho.");
        }

        score = Math.Clamp(score, 0, 100);
        var passed = score >= 75 && changesHowYouPlay && createsDecision && satisfyingVisual && allVariantsHaveBridgesAndMarkers && notJustPercent;

        return new FunReviewReport(
            passed, score, changesHowYouPlay, createsDecision, satisfyingVisual, allVariantsHaveBridgesAndMarkers, notJustPercent, findings);
    }

    public static FidelityReviewReport EvaluateStage5Fidelity(
        CharacterDossierSheet dossier,
        IndividualityDraftBundle draft)
    {
        var findings = new List<string>();
        var matched = new List<string>();
        var score = 100;

        var unresolvedCritical = dossier.Uncertainties.Count(u => u.IsCritical && !u.Resolved);
        if (unresolvedCritical > 0)
        {
            score -= 35;
            findings.Add($"Fidelidade [Incertezas]: Ficha possui {unresolvedCritical} incerteza(s) crítica(s) não resolvida(s) antes da geração.");
        }

        if (dossier.Sources.Count == 0)
        {
            score -= 20;
            findings.Add("Fidelidade [Fonte]: Ficha da Etapa 1 não citou nenhuma fonte de referência.");
        }

        if (draft.Variants.Count < 1 || draft.Variants.Count > 3)
        {
            score -= 25;
            findings.Add($"Fidelidade [Variantes]: quantidade de variantes ({draft.Variants.Count}) fora de 1..3.");
        }

        // Verifica aderência aos ExpectedMechanicTags da Ficha (ex.: mark, vow, parry, domain, displacement, dot, shield, summon)
        var actualTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in draft.Variants)
        {
            foreach (var m in v.SignatureMarkers) actualTags.Add(m);
            actualTags.Add(v.PlaystyleArchetype);
        }
        foreach (var sk in draft.NewSkills)
        {
            if (sk.BindingVow is not null) actualTags.Add("vow");
            if (sk.Conditions.Count > 0) actualTags.Add("condition");
            if (sk.ImpactDelayMs > 0) actualTags.Add("delayed_impact");
            if (sk.RequestedMechanics is not null)
                foreach (var rm in sk.RequestedMechanics) actualTags.Add(rm);
            foreach (var op in sk.Effects)
            {
                actualTags.Add(op.Op.ToString().ToLowerInvariant());
                if (op.Op is RealtimeEffectOpKind.ApplyMark or RealtimeEffectOpKind.ConsumeMark) actualTags.Add("mark");
                if (op.Op == RealtimeEffectOpKind.ParryWindow) actualTags.Add("parry");
                if (op.Op == RealtimeEffectOpKind.ExpandSpatialDomain) actualTags.Add("domain");
                if (op.Op == RealtimeEffectOpKind.Displacement) actualTags.Add("displacement");
                if (op.Op == RealtimeEffectOpKind.SummonEntity) actualTags.Add("summon");
                if (op.Op == RealtimeEffectOpKind.ShieldBarrier) actualTags.Add("shield");
                if (op.Op == RealtimeEffectOpKind.PeriodicDamage) actualTags.Add("dot");
            }
        }

        foreach (var expected in dossier.ExpectedMechanicTags)
        {
            if (actualTags.Contains(expected))
                matched.Add(expected);
            else
            {
                score -= 15;
                findings.Add($"Fidelidade [Mecânica esperada ausente]: Ficha exige '{expected}', mas não foi encontrado no rascunho.");
            }
        }

        score = Math.Clamp(score, 0, 100);
        var passed = score >= 75 && unresolvedCritical == 0 && findings.Count == 0;
        return new FidelityReviewReport(passed, score, unresolvedCritical, matched, findings);
    }

    public static CombatAndComboSimulationReport EvaluateStage6Simulation(
        IndividualityDraftBundle draft,
        PackedBundlePayload basePayload)
    {
        var failures = new List<string>();
        var mergedPayload = MergeDraftIntoPayload(draft, basePayload);
        ImmutableWorldContent content;
        try
        {
            content = ContentBundleCompiler.BuildImmutableSnapshot(mergedPayload, "stage6_sim_preview", 1);
        }
        catch (Exception ex)
        {
            return new CombatAndComboSimulationReport(false, 0, 0, 0, 0, 0, 0, [$"Falha ao compilar snapshot de simulação: {ex.Message}"]);
        }

        var skillsPassed = 0;
        foreach (var sk in draft.NewSkills)
        {
            var sim = HeadlessCombatSimulator.SimulateSkill(sk, content.TileMasks);
            if (sim.Passed)
                skillsPassed++;
            else
                failures.Add($"Simulação skill '{sk.Id}': {sim.FailureReason}");
        }

        // Monta 6 árvores reais de 6 caminhos combinando a nova individualidade com outras do catálogo
        var otherInds = content.Individualities.Keys
            .Where(id => !id.Equals(draft.Individuality.Id, StringComparison.Ordinal))
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
        var vocs = content.Vocations.Keys.OrderBy(id => id, StringComparer.Ordinal).ToList();

        var treesAssembled = 0;
        var treesValid = 0;
        var totalBridgeCombosTested = 0;
        var cyclesDetected = 0;

        if (otherInds.Count >= 2 && vocs.Count > 0)
        {
            for (var t = 0; t < 6; t++)
            {
                var partner1 = otherInds[(t * 2) % otherInds.Count];
                var partner2 = otherInds[(t * 2 + 1) % otherInds.Count];
                var voc = vocs[(t * 3) % vocs.Count];
                var inds = new[] { draft.Individuality.Id, partner1, partner2 };
                var seed = SixPathTreeEngine.DeriveDeterministicTreeSeed($"stage6_tree_{t}", voc, inds);
                var tree = SixPathTreeEngine.AssembleCharacterTree(voc, inds, seed, content);
                treesAssembled++;

                if (tree.IsValid)
                {
                    treesValid++;
                    var brSim = HeadlessCombatSimulator.SimulateBridgeCombos(tree, content);
                    totalBridgeCombosTested += brSim.TestedBridgeCount;
                    if (brSim.HasCycle) cyclesDetected++;
                    if (!brSim.Passed)
                        failures.Add($"Simulação combos árvore #{t}: {brSim.FailureReason}");
                }
                else
                {
                    failures.Add($"Árvore #{t} inválida: {string.Join("; ", tree.ValidationErrors)}");
                }
            }
        }

        var passed = failures.Count == 0 && skillsPassed == draft.NewSkills.Count && treesValid == treesAssembled && cyclesDetected == 0;
        return new CombatAndComboSimulationReport(
            passed, draft.NewSkills.Count, skillsPassed, treesAssembled, treesValid, totalBridgeCombosTested, cyclesDetected, failures);
    }

    public static PackedBundlePayload MergeDraftIntoPayload(IndividualityDraftBundle draft, PackedBundlePayload basePayload)
    {
        var glossary = new Dictionary<string, string>(basePayload.Glossary, StringComparer.Ordinal);
        foreach (var (k, v) in draft.GlossaryEntries)
            glossary[k] = v;

        var newSkillIds = draft.NewSkills.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var skills = basePayload.Skills.Where(s => !newSkillIds.Contains(s.Id)).Concat(draft.NewSkills).ToList();

        var newVarIds = draft.Variants.Select(v => v.VariantId).ToHashSet(StringComparer.Ordinal);
        var variants = (basePayload.TreeVariants ?? []).Where(v => !newVarIds.Contains(v.VariantId)).Concat(draft.Variants).ToList();

        var inds = (basePayload.Individualities ?? [])
            .Where(i => !i.Id.Equals(draft.Individuality.Id, StringComparison.Ordinal))
            .Append(draft.Individuality)
            .ToList();

        return basePayload with
        {
            Glossary = glossary,
            Skills = skills,
            Individualities = inds,
            TreeVariants = variants
        };
    }

    private static List<string> CollectTechnicalReasons(TechnicalValidationReport tech)
    {
        var list = new List<string>();
        foreach (var e in tech.SchemaErrors.Take(10))
            list.Add($"[Schema:{e.Category}:{e.ItemId}] {e.Message}");
        foreach (var ip in tech.IpLeaks.Take(10))
            list.Add($"[Anti-IP:{ip.Location}] Termo proibido: '{ip.MatchedTerm}'.");
        foreach (var pe in tech.FailedPowerEvaluations.Take(10))
            list.Add($"[PowerIndex:{pe.SkillId}] {string.Join(" | ", pe.Violations)}");
        list.AddRange(tech.MissingMechanicDiagnostics);
        list.AddRange(tech.DuplicateDiagnostics);
        return list;
    }
}
