using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Slopia.Content;
using Slopia.Contracts;

namespace ApprovalStudio;

public interface IStudioJsonLlmClient
{
    Task<string> CompleteJsonAsync(string systemPrompt, string userPrompt, double temperature, CancellationToken ct = default);
}

/// <summary>
/// Cliente HTTP OpenAI-compatível exclusivo do ApprovalStudio para Ollama / llama.cpp local.
/// Jamais referenciado por Slopia.Server ou Slopia.Client.
/// </summary>
public sealed class OllamaHttpJsonClient : IStudioJsonLlmClient
{
    private readonly HttpClient _http;
    private readonly string _model;

    public OllamaHttpJsonClient(HttpClient http, string model = "qwen2.5:14b")
    {
        _http = http;
        _model = model;
    }

    public async Task<string> CompleteJsonAsync(string systemPrompt, string userPrompt, double temperature, CancellationToken ct = default)
    {
        var payload = new
        {
            model = _model,
            temperature,
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        };

        using var resp = await _http.PostAsJsonAsync("/v1/chat/completions", payload, ct);
        resp.EnsureSuccessStatusCode();

        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var choices = doc.RootElement.GetProperty("choices");
        if (choices.GetArrayLength() == 0)
            return string.Empty;

        return choices[0].GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
    }
}

public sealed record StudioSkillDraftEnvelope(
    SpatialSkillDefinition Skill,
    Dictionary<string, string> GlossaryEntries,
    string DesignNotes);

public sealed record StudioCurationOutcome(
    bool Approved,
    int RoundsExecuted,
    SpatialSkillDefinition? ApprovedSkill,
    Dictionary<string, string>? ApprovedGlossaryEntries,
    IReadOnlyList<string> RejectionHistory);

/// <summary>
/// Curador assistido por IA em 2 Passos (Gerador -> Crítico Determinístico de 4 Portões):
/// - Nunca executa código gerado por IA: desserializa estritamente como StudioSkillDraftEnvelope (dados JSON).
/// - Em cada rodada, valida contra o pacote real: Schema + Glossário i18n, IpLeakScanner, PowerIndexCalculator e HeadlessCombatSimulator.
/// - Se houver qualquer vazamento de IP ou desvio de faixa/simulador, realimenta os erros exatos para reescrita até aprovar ou esgotar rodadas.
/// </summary>
public sealed class TwoPassStudioCurator
{
    private readonly IStudioJsonLlmClient _llm;
    private readonly int _maxRounds;

    public TwoPassStudioCurator(IStudioJsonLlmClient llm, int maxRounds = 3)
    {
        _llm = llm;
        _maxRounds = Math.Clamp(maxRounds, 1, 5);
    }

    public async Task<StudioCurationOutcome> DraftAndVerifySkillAsync(
        PrivateWorkReferenceDossier dossier,
        CharacterAbilityReference abilityRef,
        PowerGrade targetGrade,
        PackedBundlePayload basePayload,
        CancellationToken ct = default)
    {
        var rejections = new List<string>();
        var sysPrompt = BuildSystemContractPrompt(basePayload, targetGrade);
        var userPrompt = BuildGeneratorPrompt(dossier, abilityRef, targetGrade);

        string lastRawJson = string.Empty;

        for (var round = 1; round <= _maxRounds; round++)
        {
            var rawJson = round == 1
                ? await _llm.CompleteJsonAsync(sysPrompt, userPrompt, temperature: 0.75, ct)
                : await _llm.CompleteJsonAsync(sysPrompt, BuildCriticRepairPrompt(lastRawJson, rejections), temperature: 0.25, ct);

            lastRawJson = rawJson;
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                rejections.Add($"Rodada {round}: resposta JSON vazia do modelo.");
                continue;
            }

            StudioSkillDraftEnvelope? draft;
            try
            {
                draft = JsonSerializer.Deserialize<StudioSkillDraftEnvelope>(rawJson, ContentBundleCompiler.JsonOptions);
            }
            catch (Exception ex)
            {
                rejections.Add($"Rodada {round}: JSON inválido contra o schema tipado ({ex.Message}).");
                continue;
            }

            if (draft?.Skill is null || draft.GlossaryEntries is null || draft.GlossaryEntries.Count == 0)
            {
                rejections.Add($"Rodada {round}: envelope sem 'skill' ou sem 'glossaryEntries'.");
                continue;
            }

            // Monta um payload candidato isolado somando a nova skill + entradas i18n ao pacote atual
            var candidateGlossary = new Dictionary<string, string>(basePayload.Glossary, StringComparer.Ordinal);
            foreach (var (k, v) in draft.GlossaryEntries)
                candidateGlossary[k] = v;

            var candidateSkills = basePayload.Skills
                .Where(s => !s.Id.Equals(draft.Skill.Id, StringComparison.Ordinal))
                .Append(draft.Skill)
                .ToList();

            var candidatePayload = basePayload with
            {
                Glossary = candidateGlossary,
                Skills = candidateSkills
            };

            var audit = ApprovalPipeline.AuditPayload(candidatePayload);
            if (audit.IsApproved)
            {
                return new StudioCurationOutcome(
                    Approved: true,
                    RoundsExecuted: round,
                    ApprovedSkill: draft.Skill,
                    ApprovedGlossaryEntries: draft.GlossaryEntries,
                    RejectionHistory: rejections);
            }

            // Coleta todas as reprovações determinísticas dos 4 portões para alimentar a rodada do Crítico
            foreach (var se in audit.SchemaErrors)
                rejections.Add($"Rodada {round} [Schema:{se.Category}:{se.ItemId}] {se.Message}");
            foreach (var ip in audit.IpLeaks)
                rejections.Add($"Rodada {round} [Anti-IP:{ip.Location}] Termo proibido detectado: '{ip.MatchedTerm}'. Substitua por termos originais do glossário.");
            foreach (var pe in audit.PowerEvaluations.Where(e => !e.IsApproved))
                rejections.Add($"Rodada {round} [PowerIndex:{pe.SkillId}] {string.Join(" | ", pe.Violations)}");
            foreach (var sr in audit.SimulationResults.Where(s => !s.Passed))
                rejections.Add($"Rodada {round} [Simulator:{sr.SkillId}] {sr.FailureReason}");
        }

        return new StudioCurationOutcome(false, _maxRounds, null, null, rejections);
    }

    private static string BuildSystemContractPrompt(PackedBundlePayload basePayload, PowerGrade grade)
    {
        var band = basePayload.GradeBands.First(b => b.Grade == grade);
        var sources = string.Join(", ", basePayload.PowerSources.Select(s => s.Id));
        var masks = string.Join(", ", basePayload.TileMasks.Select(m => m.Id));
        var exhausts = string.Join(", ", basePayload.ExhaustGroups.Select(e => e.Id));

        return new StringBuilder()
            .AppendLine("Você é um designer de sistemas para um MMORPG 2D em tempo real estilo Tibia.")
            .AppendLine("Responda EXCLUSIVAMENTE com um objeto JSON válido para StudioSkillDraftEnvelope { skill, glossaryEntries, designNotes }.")
            .AppendLine("REGRAS INVIOLÁVEIS:")
            .AppendLine("1. PROIBIDO citar nomes de animes, personagens, técnicas originais ou feitiços do Tibia em qualquer campo ou texto i18n.")
            .AppendLine("2. Preserve 100% da mecânica, fantasia, custos, condições e evolução do poder original.")
            .AppendLine($"3. PowerSources válidas: [{sources}]. TileMasks válidas: [{masks}]. ExhaustGroups: [{exhausts}].")
            .AppendLine($"4. Grau alvo: {grade} -> Faixa PowerIndex permitida: [{band.MinPowerIndex}..{band.MaxPowerIndex}], mínimo de restrições: {band.MinRequiredConstraints}, max CC duty cycle: {band.MaxCrowdControlDutyCycle:P0}.")
            .ToString();
    }

    private static string BuildGeneratorPrompt(PrivateWorkReferenceDossier dossier, CharacterAbilityReference ability, PowerGrade grade) =>
        $"Obra de referência privada (NUNCA citar no output): {dossier.OriginalWorkTitle} (Prioridade #{dossier.PriorityOrder})\n" +
        $"Regras do sistema original: {dossier.PowerSystemRules}\n" +
        $"Papel do personagem ({ability.CharacterRole}): {ability.OriginalCharacterAndTechnique}\n" +
        $"Funcionamento a traduzir fielmente para grid 20Hz em tempo real: {ability.MechanicFantasyAndRules}\n" +
        $"Gere a skill no grau {grade} usando chaves i18n originais em PT-BR.";

    private static string BuildCriticRepairPrompt(string previousJson, IReadOnlyList<string> rejections) =>
        $"O rascunho JSON anterior foi REPROVADO pelos validadores determinísticos:\n" +
        string.Join("\n", rejections.TakeLast(8)) +
        $"\n\nCorrija TODOS os erros acima preservando a mecânica fiel e devolva apenas o JSON corrigido:\n{previousJson}";
}
