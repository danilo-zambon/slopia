using System.Text;
using System.Text.Json;
using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.World.ClassWorldMechanics;

namespace Slopia.AI;

/// <summary>
/// Dossiê completo de 12 parâmetros entregue ao Pipeline IA de Alta Potência (Gerador -> Crítico)
/// para garantir habilidades ricas, coerentes com as 3+ mecânicas de classe e 100% únicas entre personagens.
/// </summary>
public sealed record SkillAiContextPacket(
    BaseClassDefinition BirthClass,
    BaseClassDefinition SpecializedClass,
    CharacterInnateMechanic Individuality,
    string RouteId,
    string RouteName,
    string ComboTag,
    IReadOnlyList<SkillTreeNode> BaseRouteNodes,
    IReadOnlyCollection<string> ForbiddenGlobalNames,
    IReadOnlyCollection<string> ForbiddenGlobalFingerprints,
    string CharacterMotifSalt,
    double CreativityDial,
    int MaxCritiqueRounds);

public sealed record TwoStepRouteRefinementResult(
    List<SkillTreeNode> RefinedNodes,
    bool GeneratedByLlm,
    int CritiqueRoundsExecuted,
    int RewrittenByCriticCount,
    List<string> CritiqueSummaries);

public sealed record TwoStepInnateGenerationResult(
    CharacterInnateMechanic Individuality,
    bool GeneratedByLlm,
    int CritiqueRoundsExecuted);

/// <summary>
/// Orquestrador do Pipeline de IA em 2 Passos (Agente Gerador -> Agente Crítico de Originalidade)
/// com perfis separados de inferência multi-parâmetros, registro anti-duplicata global e fallback determinístico instantâneo.
/// </summary>
public sealed class TwoStepSkillAiOrchestrator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly string[] ForbiddenCliches =
    [
        "golpe forte", "ataque forte", "bola de fogo", "corte rapido", "corte rápido",
        "ataque magico", "ataque mágico", "poder oculto", "explosao magica", "explosão mágica",
        "golpe pesado simples", "cura basica", "cura básica", "escudo simples"
    ];

    private static readonly string[] ForbiddenExternalBrands =
    [
        "naruto", "bleach", "one piece", "dragon ball", "jujutsu", "solo leveling",
        "hunter x hunter", "demon slayer", "kimetsu", "my hero", "boku no hero",
        "pokemon", "pokémon", "yugioh", "yu-gi-oh", "dark souls", "elden ring",
        "hollow knight", "witcher", "god of war", "chainsaw man", "mob psycho",
        "gurren lagann", "fate stay", "final fantasy", "tibia", "league of legends"
    ];

    private readonly ILocalLlmClient _llm;
    private readonly AiOptions _options;
    private readonly string _systemCore;
    private readonly string _dslSpec;
    private readonly string _innateContract;
    private readonly string _generatorContract;
    private readonly string _criticContract;

    public TwoStepSkillAiOrchestrator(ILocalLlmClient llm, AiOptions options, string? promptsDir = null)
    {
        _llm = llm;
        _options = options;
        var dir = promptsDir ?? LocatePromptsDir();
        _systemCore = ReadPromptOrDefault(dir, "00-system-core.md", "Responda exclusivamente em JSON válido e texto em PT-BR.");
        _dslSpec = ReadPromptOrDefault(dir, "01-effect-dsl-spec.md", "Use apenas operações válidas da Effect DSL v6.");
        _innateContract = ReadPromptOrDefault(dir, "07-innate-awakening-contract.md", "Gere uma Individualidade Única declarativa em JSON.");
        _generatorContract = ReadPromptOrDefault(dir, "08-route-generator-contract.md", "Gere skills 100% únicas para a rota em JSON.");
        _criticContract = ReadPromptOrDefault(dir, "09-route-critic-contract.md", "Audite e reescreva skills genéricas ou duplicadas em JSON.");
    }

    public async Task<TwoStepInnateGenerationResult> GenerateInnateAndCoreTwoStepAsync(
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        string characterSalt,
        IReadOnlyCollection<string> forbiddenGlobalNames,
        CancellationToken ct = default)
    {
        var fallback = CharacterInnateSynthesizer.SynthesizeDeterministic(birthClass, specializedClass, characterSalt);
        if (!_options.Enabled)
            return new TwoStepInnateGenerationResult(fallback, false, 0);

        var seed = (int)CharacterInnateSynthesizer.ComputeStableHash($"innate|{birthClass.Id}|{specializedClass.Id}|{characterSalt}");
        var birthWorld = WorldClassMechanicRegistry.GetOrNull(birthClass.Id);
        var specWorld = WorldClassMechanicRegistry.GetOrNull(specializedClass.Id);

        var sysPrompt = $"{_systemCore}\n\n{_innateContract}\n\n{_dslSpec}";
        var userPrompt = new StringBuilder()
            .AppendLine($"Classe de Nascença: {birthClass.Name} ({birthClass.Archetype}) | Recurso: {birthClass.ResourceName}")
            .AppendLine($"  Mecânicas de Combate: {string.Join(" ; ", birthClass.UniqueMechanics)}")
            .AppendLine($"  Gameplay Fora de Combate: {birthWorld?.PassiveName} — {birthWorld?.PassiveDescription} | Campo [F]: {birthWorld?.FieldAbilityName}")
            .AppendLine($"Classe Especializada: {specializedClass.Name} ({specializedClass.Archetype}) | Recurso: {specializedClass.ResourceName}")
            .AppendLine($"  Mecânicas de Combate: {string.Join(" ; ", specializedClass.UniqueMechanics)}")
            .AppendLine($"  Gameplay Fora de Combate: {specWorld?.PassiveName} — {specWorld?.PassiveDescription} | Campo [G]: {specWorld?.FieldAbilityName}")
            .AppendLine($"Semente Exclusiva do Personagem: {characterSalt} | Criatividade: {_options.CreativityDial:F2}")
            .AppendLine($"Nomes PROIBIDOS (já existentes no servidor): {string.Join(", ", forbiddenGlobalNames.Take(40))}")
            .AppendLine("Crie uma Individualidade Única que funda os conceitos das 2 classes sem citar nomes externos.")
            .ToString();

        var genProfile = AiGenerationProfile.ForGenerator(_options, seed);
        var rawJson = await _llm.CompleteJsonAsync(sysPrompt, userPrompt, genProfile, ct);
        if (string.IsNullOrWhiteSpace(rawJson))
            return new TwoStepInnateGenerationResult(fallback, false, 0);

        var parsed = TryParseInnate(rawJson, fallback, forbiddenGlobalNames);
        if (parsed is null)
            return new TwoStepInnateGenerationResult(fallback, false, 0);

        // Passo 2: Crítico avalia se a Individualidade é original e sem clichês
        var criticProfile = AiGenerationProfile.ForCritic(_options, seed + 1);
        var criticUser = $"Audite esta Individualidade JSON quanto a clichês, vazamento de nomes externos e originalidade real.\n" +
                         $"Nomes proibidos: {string.Join(", ", forbiddenGlobalNames.Take(30))}\n" +
                         $"Se estiver excelente, devolva o mesmo JSON aprimorado; se houver clichê, reescreva completamente.\nJSON:\n{rawJson}";
        var critJson = await _llm.CompleteJsonAsync(sysPrompt, criticUser, criticProfile, ct);
        var finalInnate = !string.IsNullOrWhiteSpace(critJson)
            ? (TryParseInnate(critJson, parsed, forbiddenGlobalNames) ?? parsed)
            : parsed;

        return new TwoStepInnateGenerationResult(finalInnate, true, string.IsNullOrWhiteSpace(critJson) ? 0 : 1);
    }

    public async Task<TwoStepRouteRefinementResult> RefineRouteTwoStepAsync(
        SkillAiContextPacket packet,
        CancellationToken ct = default)
    {
        var baseList = packet.BaseRouteNodes.ToList();
        if (!_options.Enabled || baseList.Count == 0)
            return new TwoStepRouteRefinementResult(baseList, false, 0, 0, []);

        var seed = (int)CharacterInnateSynthesizer.ComputeStableHash($"{packet.RouteId}|{packet.CharacterMotifSalt}|{packet.Individuality.Id}");
        var genSys = $"{_systemCore}\n\n{_generatorContract}\n\n{_dslSpec}";
        var genUser = Build12ParameterDossierPrompt(packet);

        // PASSO 1: Agente Gerador (alta criatividade, top_p/top_k/repeat_penalty/num_ctx)
        var genProfile = AiGenerationProfile.ForGenerator(_options, seed);
        var genRaw = await _llm.CompleteJsonAsync(genSys, genUser, genProfile, ct);
        if (string.IsNullOrWhiteSpace(genRaw))
            return new TwoStepRouteRefinementResult(baseList, false, 0, 0, []);

        var workingNodes = ApplyGeneratedNodesOverlay(baseList, genRaw, packet, out var appliedGenCount);
        if (appliedGenCount == 0)
            return new TwoStepRouteRefinementResult(baseList, false, 0, 0, []);

        // PASSO 2: Agente Crítico de Originalidade & Fechamento de Combos (1..3 rodadas)
        var criticSys = $"{_systemCore}\n\n{_criticContract}\n\n{_dslSpec}";
        var maxRounds = Math.Clamp(packet.MaxCritiqueRounds > 0 ? packet.MaxCritiqueRounds : _options.MaxCritiqueRounds, 1, 3);
        var roundsDone = 0;
        var totalRewritten = 0;
        var summaries = new List<string>();

        for (var round = 1; round <= maxRounds; round++)
        {
            var localIssues = DetectWeakOrDuplicateNodes(workingNodes, packet);
            var criticPrompt = BuildCriticAuditPrompt(packet, workingNodes, localIssues, round);
            var critProfile = AiGenerationProfile.ForCritic(_options, seed + (round * 31));
            var critRaw = await _llm.CompleteJsonAsync(criticSys, criticPrompt, critProfile, ct);
            if (string.IsNullOrWhiteSpace(critRaw))
                break;

            roundsDone++;
            var (rewritten, approved, summary) = ApplyCriticRewritesOverlay(workingNodes, critRaw, packet);
            totalRewritten += rewritten;
            if (!string.IsNullOrWhiteSpace(summary))
                summaries.Add(summary);

            if (approved && DetectWeakOrDuplicateNodes(workingNodes, packet).Count == 0)
                break;
        }

        // Garantia final determinística: zero nomes repetidos ou clichês residuais
        EnforceHardUniqueness(workingNodes, packet.ForbiddenGlobalNames);

        return new TwoStepRouteRefinementResult(workingNodes, true, roundsDone, totalRewritten, summaries);
    }

    public async Task<InnateAwakeningMilestone> GenerateAwakeningMilestoneTwoStepAsync(
        CharacterInnateMechanic innate,
        int milestoneLevel,
        string chosenRouteSignature,
        StatKind primaryStat,
        CancellationToken ct = default)
    {
        var fallback = CharacterInnateSynthesizer.SynthesizeMilestoneDeterministic(innate, milestoneLevel, chosenRouteSignature, primaryStat);
        if (!_options.Enabled)
            return fallback;

        var seed = (int)CharacterInnateSynthesizer.ComputeStableHash($"ms|{innate.Id}|{milestoneLevel}|{chosenRouteSignature}");
        var sys = $"{_systemCore}\n\n{_innateContract}";
        var user = $"Gere o Despertar de Nível {milestoneLevel} para a Individualidade [{innate.Name}] ({innate.ThemeSummary}).\n" +
                   $"Rotas realmente escolhidas pelo jogador: {chosenRouteSignature}.\n" +
                   $"Retorne JSON: {{ \"name\": \"...\", \"description\": \"...\" }} em PT-BR sem nomes externos.";

        var raw = await _llm.CompleteJsonAsync(sys, user, AiGenerationProfile.ForGenerator(_options, seed), ct);
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var name = doc.RootElement.TryGetProperty("name", out var nEl) ? nEl.GetString()?.Trim() : null;
            var desc = doc.RootElement.TryGetProperty("description", out var dEl) ? dEl.GetString()?.Trim() : null;
            if (!string.IsNullOrWhiteSpace(name) && !ContainsForbiddenBrand(name) &&
                !string.IsNullOrWhiteSpace(desc) && !ContainsForbiddenBrand(desc))
            {
                return new InnateAwakeningMilestone
                {
                    UnlockLevel = fallback.UnlockLevel,
                    Name = name.Length > 54 ? name[..54] : name,
                    Description = desc.Length > 220 ? desc[..220] : desc,
                    BonusEffects = fallback.BonusEffects,
                    AwakenedFormVisual = fallback.AwakenedFormVisual,
                    PersonalDomainRule = fallback.PersonalDomainRule,
                    PersonalDomainTheme = fallback.PersonalDomainTheme,
                    ChosenRouteSignature = chosenRouteSignature,
                    GeneratedByAi = true
                };
            }
        }
        catch { }

        return fallback;
    }

    private string Build12ParameterDossierPrompt(SkillAiContextPacket p)
    {
        var bScript = ClassScriptRegistry.Default.GetOrNull(p.BirthClass.Id);
        var sScript = ClassScriptRegistry.Default.GetOrNull(p.SpecializedClass.Id);
        var bWorld = WorldClassMechanicRegistry.GetOrNull(p.BirthClass.Id);
        var sWorld = WorldClassMechanicRegistry.GetOrNull(p.SpecializedClass.Id);

        var sb = new StringBuilder();
        sb.AppendLine("=== DOSSIÊ DE 12 PARÂMETROS (IA DE HABILIDADES v6.0) ===");
        sb.AppendLine($"1. Classe Nascença: {p.BirthClass.Name} | Recurso: {p.BirthClass.ResourceName} | 3+ Mecânicas: {string.Join(" ; ", p.BirthClass.UniqueMechanics)} | Guia Interno: {bScript?.InternalReferenceGuide}");
        sb.AppendLine($"2. Classe Especializada: {p.SpecializedClass.Name} | Recurso: {p.SpecializedClass.ResourceName} | 3+ Mecânicas: {string.Join(" ; ", p.SpecializedClass.UniqueMechanics)} | Guia Interno: {sScript?.InternalReferenceGuide}");
        sb.AppendLine($"3. Individualidade Única: {p.Individuality.Name} ({p.Individuality.Title}) | Recurso: {p.Individuality.ResourceName} | Fenômenos: {string.Join(",", p.Individuality.PhenomenonTags)} | Resumo: {p.Individuality.ThemeSummary}");
        sb.AppendLine($"4. Rota Alvo: {p.RouteId} — {p.RouteName} | ComboTag da Rota: {p.ComboTag} | Quantidade de nós: {p.BaseRouteNodes.Count}");
        sb.AppendLine($"5. Nomes PROIBIDOS (unicidade global cross-personagem): {string.Join(", ", p.ForbiddenGlobalNames.Take(60))}");
        sb.AppendLine($"6. Operações DSL v6 disponíveis (58): MultiHit, ComboTagApply, ComboTagConsume, ConditionalBranch, ClassResourceOp, ClassModeShift, ResourceConvert, DelayTrigger, AllyLinkBuff, TargetDisplace, StealBuff, OverworldSkillMod, PhenomenonSeed, InnatePulse, KeystoneRuleMod + 43 ops clássicas.");
        sb.AppendLine($"7. Condições (20) & Mutadores (18): TargetMarked, TargetHasComboTag, SelfBelow50Hp, LastActionWasSetup, DomainActiveAlly | IgnoreShields, ArmorShredOnMultiHit, EchoAtHalfPower, RefundMpOnKill, ConvertOverhealToShield, DoublePhenomenonSeed.");
        sb.AppendLine($"8. Hooks de Gameplay Overworld: [F] {bWorld?.PassiveName}/{bWorld?.FieldAbilityName} | [G] {sWorld?.PassiveName}/{sWorld?.FieldAbilityName}");
        sb.AppendLine($"9. Criatividade: {p.CreativityDial:F2} | 10. Rodadas de Crítica: {p.MaxCritiqueRounds}");
        sb.AppendLine($"11. Clichês PROIBIDOS: {string.Join(", ", ForbiddenCliches)}");
        sb.AppendLine($"12. Semente Poética Exclusiva do Personagem: {p.CharacterMotifSalt}");
        sb.AppendLine("\nEsqueleto da Rota (preserve cada nodeId, ring, comboRole, requiredLevel e isWorldGameplayNode):");
        foreach (var n in p.BaseRouteNodes)
        {
            sb.AppendLine($"- {n.NodeId} | Anel {n.Ring} | Nv.{n.RequiredLevel} | Papel:{n.ComboRole} | Raridade:{n.Rarity} | Tipo:{n.Skill.Kind} | Mundo:{n.IsWorldGameplayNode} | Base:'{n.Skill.Name}'");
        }
        return sb.ToString();
    }

    private static string BuildCriticAuditPrompt(
        SkillAiContextPacket packet,
        List<SkillTreeNode> currentNodes,
        List<string> detectedIssues,
        int round)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== RODADA DE CRÍTICA #{round} — ROTA {packet.RouteId} ({packet.RouteName}) ===");
        sb.AppendLine($"ComboTag obrigatória da rota: {packet.ComboTag} | Individualidade: {packet.Individuality.Name}");
        if (detectedIssues.Count > 0)
        {
            sb.AppendLine("Problemas detectados automaticamente pelo Auditor Determinístico (CORRIJA TODOS):");
            foreach (var issue in detectedIssues.Take(12))
                sb.AppendLine($"  * {issue}");
        }
        sb.AppendLine($"Nomes proibidos globais: {string.Join(", ", packet.ForbiddenGlobalNames.Take(40))}");
        sb.AppendLine("Nós atuais para auditar:");
        foreach (var n in currentNodes)
        {
            var ops = string.Join("+", n.Skill.Effects.Select(e => e.Op.ToString()));
            sb.AppendLine($"- {n.NodeId} | Papel:{n.ComboRole} | Nome:'{n.Skill.Name}' | Ops:[{ops}] | Desc:'{n.Skill.Description}'");
        }
        return sb.ToString();
    }

    private static List<string> DetectWeakOrDuplicateNodes(List<SkillTreeNode> nodes, SkillAiContextPacket packet)
    {
        var issues = new List<string>();
        var seenNames = new HashSet<string>(packet.ForbiddenGlobalNames, StringComparer.OrdinalIgnoreCase);
        var seenSigs = new HashSet<string>(StringComparer.Ordinal);

        foreach (var n in nodes)
        {
            var lowerName = n.Skill.Name.Trim().ToLowerInvariant();
            if (ForbiddenCliches.Any(c => lowerName.Contains(c, StringComparison.OrdinalIgnoreCase)))
                issues.Add($"{n.NodeId}: nome clichê '{n.Skill.Name}'");
            if (ContainsForbiddenBrand(n.Skill.Name) || ContainsForbiddenBrand(n.Skill.Description))
                issues.Add($"{n.NodeId}: contém referência externa proibida");
            if (!seenNames.Add(n.Skill.Name))
                issues.Add($"{n.NodeId}: nome duplicado ou já existente globalmente '{n.Skill.Name}'");
            if (n.Skill.Kind == SkillKind.Active && n.Skill.Effects.Count == 1 && n.Skill.Effects[0].Op == EffectOp.Damage && n.Skill.Effects[0].Mutator == SkillMutatorKind.None)
                issues.Add($"{n.NodeId}: skill ativa genérica (apenas Damage puro sem mutador/combo)");
            var sig = SkillDiversityAuditor.ComputeStructuralSignature(n.Skill, n.ComboRole, n.Ring);
            if (!seenSigs.Add(sig))
                issues.Add($"{n.NodeId}: assinatura estrutural duplicada dentro da rota");
        }
        return issues;
    }

    private static List<SkillTreeNode> ApplyGeneratedNodesOverlay(
        List<SkillTreeNode> baseNodes,
        string rawJson,
        SkillAiContextPacket packet,
        out int appliedCount)
    {
        appliedCount = 0;
        var result = new List<SkillTreeNode>(baseNodes);
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            if (!doc.RootElement.TryGetProperty("nodes", out var nodesEl) || nodesEl.ValueKind != JsonValueKind.Array)
                return result;

            foreach (var item in nodesEl.EnumerateArray())
            {
                if (TryBuildValidatedOverlayNode(item, result, packet, out var idx, out var replaced))
                {
                    result[idx] = replaced;
                    appliedCount++;
                }
            }
        }
        catch { }
        return result;
    }

    private static (int RewrittenCount, bool Approved, string Summary) ApplyCriticRewritesOverlay(
        List<SkillTreeNode> currentNodes,
        string rawJson,
        SkillAiContextPacket packet)
    {
        var rewritten = 0;
        var approved = false;
        var summary = string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.TryGetProperty("approved", out var appEl) && appEl.ValueKind == JsonValueKind.True)
                approved = true;
            if (doc.RootElement.TryGetProperty("critiqueSummary", out var sumEl))
                summary = sumEl.GetString() ?? string.Empty;

            if (doc.RootElement.TryGetProperty("rewrittenNodes", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    if (TryBuildValidatedOverlayNode(item, currentNodes, packet, out var idx, out var replaced))
                    {
                        currentNodes[idx] = replaced;
                        rewritten++;
                    }
                }
            }
        }
        catch { }
        return (rewritten, approved, summary);
    }

    private static bool TryBuildValidatedOverlayNode(
        JsonElement item,
        List<SkillTreeNode> currentNodes,
        SkillAiContextPacket packet,
        out int matchIndex,
        out SkillTreeNode replaced)
    {
        matchIndex = -1;
        replaced = null!;

        if (!item.TryGetProperty("nodeId", out var idEl))
            return false;
        var nodeId = idEl.GetString();
        if (string.IsNullOrWhiteSpace(nodeId))
            return false;

        matchIndex = currentNodes.FindIndex(n => n.NodeId.Equals(nodeId, StringComparison.OrdinalIgnoreCase));
        if (matchIndex < 0)
            return false;

        var original = currentNodes[matchIndex];
        var name = item.TryGetProperty("name", out var nEl) ? nEl.GetString()?.Trim() : null;
        var desc = item.TryGetProperty("description", out var dEl) ? dEl.GetString()?.Trim() : null;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(desc))
            return false;
        if (ContainsForbiddenBrand(name) || ContainsForbiddenBrand(desc))
            return false;

        var effects = original.Skill.Effects;
        if (item.TryGetProperty("effects", out var effEl) && effEl.ValueKind == JsonValueKind.Array)
        {
            var parsedEffs = JsonSerializer.Deserialize<List<EffectOperation>>(effEl.GetRawText(), JsonOptions);
            if (parsedEffs is { Count: > 0 })
                effects = parsedEffs;
        }

        // Preserva OverworldSkillMod em nós de Gameplay de Mundo!
        if (original.IsWorldGameplayNode && !effects.Any(e => e.Op == EffectOp.OverworldSkillMod))
        {
            var origWorld = original.Skill.Effects.FirstOrDefault(e => e.Op == EffectOp.OverworldSkillMod);
            if (origWorld is not null)
                effects = [origWorld, .. effects.Take(2)];
        }

        var mpCost = item.TryGetProperty("mpCost", out var mpEl) && mpEl.TryGetInt32(out var parsedMp)
            ? parsedMp
            : original.Skill.MpCost;

        var rawSkill = new SkillDefinition
        {
            Id = original.Skill.Id,
            Name = name.Length > 42 ? name[..42] : name,
            Description = desc.Length > 210 ? desc[..210] : desc,
            Kind = original.Skill.Kind,
            Target = original.Skill.Kind == SkillKind.Passive ? SkillTarget.Self : original.Skill.Target,
            Element = item.TryGetProperty("element", out var eEl) && Enum.TryParse<ElementType>(eEl.GetString(), true, out var elVal) ? elVal : original.Skill.Element,
            MpCost = original.Skill.Kind == SkillKind.Passive ? 0 : Math.Clamp(mpCost, 4, 65),
            AtbCost = original.Skill.AtbCost,
            VisualFx = original.Skill.VisualFx,
            Effects = effects,
            Tags = [.. original.Skill.Tags, "ia_2passos"]
        };

        var rarityMult = original.Rarity switch
        {
            SkillRarity.Anomalia or SkillRarity.Mitica => 1.55,
            SkillRarity.Lendaria => 1.40,
            SkillRarity.Epica => 1.25,
            SkillRarity.Rara => 1.12,
            _ => 1.0
        };
        var validated = PowerBudgetValidator.ValidateAndNormalize(rawSkill, original.RequiredLevel, rarityMult).Skill;
        if (validated.Kind == SkillKind.Active)
            validated.Visual = SkillVisualBlueprintGenerator.GenerateForSkillOrNull(validated);

        replaced = new SkillTreeNode
        {
            NodeId = original.NodeId,
            ClassId = original.ClassId,
            Tier = original.Tier,
            RequiredLevel = original.RequiredLevel,
            ParentNodeId = original.ParentNodeId,
            ParentNodeIds = original.ParentNodeIds,
            Skill = validated,
            Rarity = original.Rarity,
            MaxRank = original.MaxRank,
            TreeSlot = original.TreeSlot,
            BranchIndex = original.BranchIndex,
            RowIndex = original.RowIndex,
            BranchName = original.BranchName,
            InspirationTag = original.InspirationTag,
            IconSymbol = original.IconSymbol,
            PowerRating = SkillPowerEvaluator.CalculatePower(validated),
            ComplexityRating = SkillComplexityEvaluator.CalculateComplexity(validated),
            IsRareAnomaly = original.IsRareAnomaly,
            IsSignatureSkill = original.IsSignatureSkill,
            Ring = original.Ring,
            RouteIndex = original.RouteIndex,
            RouteId = original.RouteId,
            AngleRad = original.AngleRad,
            PosX = original.PosX,
            PosY = original.PosY,
            ComboRole = original.ComboRole,
            ComboWithNodeIds = original.ComboWithNodeIds,
            ComboTagsProduced = original.ComboTagsProduced,
            ComboTagsConsumed = original.ComboTagsConsumed,
            PointCost = original.PointCost,
            IsAdaptiveApex = original.IsAdaptiveApex,
            IsWorldGameplayNode = original.IsWorldGameplayNode,
            IsBridgeNode = original.IsBridgeNode,
            IsRefinedByAi = true,
            StructuralSignature = SkillDiversityAuditor.ComputeStructuralSignature(validated, original.ComboRole, original.Ring)
        };
        return true;
    }

    private static CharacterInnateMechanic? TryParseInnate(
        string rawJson,
        CharacterInnateMechanic fallback,
        IReadOnlyCollection<string> forbiddenNames)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            var name = root.TryGetProperty("name", out var nEl) ? nEl.GetString()?.Trim() : null;
            var title = root.TryGetProperty("title", out var tEl) ? tEl.GetString()?.Trim() : null;
            var summary = root.TryGetProperty("themeSummary", out var sEl) ? sEl.GetString()?.Trim() : null;
            var resName = root.TryGetProperty("resourceName", out var rEl) ? rEl.GetString()?.Trim() : null;

            if (string.IsNullOrWhiteSpace(name) || ContainsForbiddenBrand(name) ||
                forbiddenNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                return null;
            if (!string.IsNullOrWhiteSpace(summary) && ContainsForbiddenBrand(summary))
                return null;

            var tags = new List<PhenomenonTag>();
            if (root.TryGetProperty("phenomenonTags", out var ptEl) && ptEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in ptEl.EnumerateArray())
                {
                    if (Enum.TryParse<PhenomenonTag>(item.GetString(), true, out var pt) && !tags.Contains(pt))
                        tags.Add(pt);
                }
            }
            if (tags.Count == 0) tags.AddRange(fallback.PhenomenonTags);

            var coreSkill = fallback.CoreSkill;
            if (root.TryGetProperty("coreSkill", out var csEl) && csEl.ValueKind == JsonValueKind.Object)
            {
                var parsedCore = JsonSerializer.Deserialize<SkillDefinition>(csEl.GetRawText(), JsonOptions);
                if (parsedCore is not null && !string.IsNullOrWhiteSpace(parsedCore.Name) && !ContainsForbiddenBrand(parsedCore.Name))
                {
                    coreSkill = PowerBudgetValidator.ValidateAndNormalize(parsedCore, level: 5, tierOrRarityMultiplier: 1.35).Skill;
                    coreSkill.Visual = SkillVisualBlueprintGenerator.GenerateForSkill(coreSkill);
                }
            }

            var payoff = fallback.PayoffEffects;
            if (root.TryGetProperty("payoffEffects", out var peEl) && peEl.ValueKind == JsonValueKind.Array)
            {
                var parsedPayoff = JsonSerializer.Deserialize<List<EffectOperation>>(peEl.GetRawText(), JsonOptions);
                if (parsedPayoff is { Count: > 0 })
                    payoff = parsedPayoff.Take(3).ToList();
            }

            var visual = new InnateVisualIdentity(
                ReadHexOrDefault(root, "primaryColorHex", fallback.VisualIdentity.PrimaryColorHex),
                ReadHexOrDefault(root, "secondaryColorHex", fallback.VisualIdentity.SecondaryColorHex),
                ReadHexOrDefault(root, "accentColorHex", fallback.VisualIdentity.AccentColorHex),
                fallback.VisualIdentity.AuraShape,
                fallback.VisualIdentity.ParticleStyle);

            return new CharacterInnateMechanic
            {
                Id = fallback.Id,
                Name = name.Length > 44 ? name[..44] : name,
                Title = !string.IsNullOrWhiteSpace(title) ? title : fallback.Title,
                ThemeSummary = !string.IsNullOrWhiteSpace(summary) ? summary : fallback.ThemeSummary,
                ResourceName = !string.IsNullOrWhiteSpace(resName) ? resName : fallback.ResourceName,
                MaxStacks = root.TryGetProperty("maxStacks", out var msEl) && msEl.TryGetInt32(out var ms) ? Math.Clamp(ms, 3, 7) : fallback.MaxStacks,
                OverloadThreshold = root.TryGetProperty("overloadThreshold", out var otEl) && otEl.TryGetInt32(out var ot) ? Math.Clamp(ot, 3, 6) : fallback.OverloadThreshold,
                TriggerEvent = root.TryGetProperty("triggerEvent", out var teEl) && Enum.TryParse<PassiveTriggerEvent>(teEl.GetString(), true, out var te) ? te : fallback.TriggerEvent,
                TriggerCondition = root.TryGetProperty("triggerCondition", out var tcEl) && Enum.TryParse<SkillConditionKind>(tcEl.GetString(), true, out var tc) ? tc : fallback.TriggerCondition,
                BindingConditionText = root.TryGetProperty("bindingConditionText", out var bcEl) && !string.IsNullOrWhiteSpace(bcEl.GetString()) ? bcEl.GetString()! : fallback.BindingConditionText,
                PayoffEffects = payoff,
                PhenomenonTags = tags,
                VisualIdentity = visual,
                CoreSkill = coreSkill,
                AwakeningStage = 1,
                GeneratedByAi = true,
                CharacterSalt = fallback.CharacterSalt
            };
        }
        catch
        {
            return null;
        }
    }

    private static void EnforceHardUniqueness(List<SkillTreeNode> nodes, IReadOnlyCollection<string> forbiddenGlobal)
    {
        var used = new HashSet<string>(forbiddenGlobal, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < nodes.Count; i++)
        {
            var n = nodes[i];
            if (used.Add(n.Skill.Name))
                continue;

            var suffix = 2;
            string uniqueName;
            do
            {
                uniqueName = $"{n.Skill.Name} {suffix++}";
            } while (!used.Add(uniqueName));

            var renamed = new SkillDefinition
            {
                Id = n.Skill.Id,
                Name = uniqueName,
                Description = n.Skill.Description,
                Kind = n.Skill.Kind,
                Target = n.Skill.Target,
                Element = n.Skill.Element,
                MpCost = n.Skill.MpCost,
                AtbCost = n.Skill.AtbCost,
                VisualFx = n.Skill.VisualFx,
                Visual = n.Skill.Visual,
                Effects = n.Skill.Effects,
                Tags = n.Skill.Tags
            };
            nodes[i] = new SkillTreeNode
            {
                NodeId = n.NodeId,
                ClassId = n.ClassId,
                Tier = n.Tier,
                RequiredLevel = n.RequiredLevel,
                ParentNodeId = n.ParentNodeId,
                ParentNodeIds = n.ParentNodeIds,
                Skill = renamed,
                Rarity = n.Rarity,
                MaxRank = n.MaxRank,
                TreeSlot = n.TreeSlot,
                BranchIndex = n.BranchIndex,
                RowIndex = n.RowIndex,
                BranchName = n.BranchName,
                InspirationTag = n.InspirationTag,
                IconSymbol = n.IconSymbol,
                PowerRating = n.PowerRating,
                ComplexityRating = n.ComplexityRating,
                IsRareAnomaly = n.IsRareAnomaly,
                IsSignatureSkill = n.IsSignatureSkill,
                Ring = n.Ring,
                RouteIndex = n.RouteIndex,
                RouteId = n.RouteId,
                AngleRad = n.AngleRad,
                PosX = n.PosX,
                PosY = n.PosY,
                ComboRole = n.ComboRole,
                ComboWithNodeIds = n.ComboWithNodeIds,
                ComboTagsProduced = n.ComboTagsProduced,
                ComboTagsConsumed = n.ComboTagsConsumed,
                PointCost = n.PointCost,
                IsAdaptiveApex = n.IsAdaptiveApex,
                IsWorldGameplayNode = n.IsWorldGameplayNode,
                IsBridgeNode = n.IsBridgeNode,
                IsRefinedByAi = n.IsRefinedByAi,
                StructuralSignature = n.StructuralSignature
            };
        }
    }

    private static bool ContainsForbiddenBrand(string text) =>
        ForbiddenExternalBrands.Any(b => text.Contains(b, StringComparison.OrdinalIgnoreCase));

    private static string ReadHexOrDefault(JsonElement root, string prop, string fallback)
    {
        if (root.TryGetProperty(prop, out var el))
        {
            var s = el.GetString()?.Trim();
            if (!string.IsNullOrWhiteSpace(s) && s.StartsWith('#') && (s.Length == 7 || s.Length == 9))
                return s;
        }
        return fallback;
    }

    private static string ReadPromptOrDefault(string dir, string fileName, string fallback)
    {
        var path = Path.Combine(dir, fileName);
        return File.Exists(path) ? File.ReadAllText(path) : fallback;
    }

    private static string LocatePromptsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 6 && dir is not null; i++)
        {
            var cand = Path.Combine(dir.FullName, "data", "ai-prompts");
            if (Directory.Exists(cand))
                return cand;
            dir = dir.Parent;
        }
        return Path.Combine(Directory.GetCurrentDirectory(), "data", "ai-prompts");
    }
}
