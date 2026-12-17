using System.Globalization;
using System.Text.Json;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

namespace Slopia.AI;

public sealed record GeneratedItemIdentity(string Name, string Description, SkillDefinition GrantedSkill, bool GeneratedByLlm);
public sealed record GeneratedMonsterSkill(SkillDefinition Skill, bool GeneratedByLlm);
public sealed record GeneratedSkillTreeTier(List<SkillTreeNode> Nodes, bool GeneratedByLlm);
public sealed record GeneratedNpcReply(string Reply, string Action, int ReputationDelta, string MemorySummary, bool GeneratedByLlm);

public interface IAiContentService
{
    bool IsAvailable { get; }
    Task<string> HealthCheckAsync(CancellationToken cancellationToken = default);

    Task<GeneratedSkillTreeTier> GenerateSkillTreeTierAsync(
        BaseClassDefinition targetClass,
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        int tier,
        string? parentNodeId,
        CancellationToken cancellationToken = default);

    Task<GeneratedItemIdentity> GenerateItemIdentityAsync(
        EquipmentSlot slot,
        ItemRarity rarity,
        int level,
        BaseClassDefinition? birthClass,
        BaseClassDefinition? specializedClass,
        CancellationToken cancellationToken = default);

    Task<GeneratedMonsterSkill> GenerateMonsterSkillAsync(
        string monsterName,
        BiomeType biome,
        int level,
        CancellationToken cancellationToken = default);

    Task<GeneratedNpcReply> GenerateNpcReplyAsync(
        string npcName,
        string npcRole,
        string npcPersonality,
        int reputation,
        string worldContext,
        string calculatedPricesSummary,
        IReadOnlyList<string> allowedActions,
        string rawPlayerUtterance,
        CancellationToken cancellationToken = default);

    Task<SpriteCoherenceVerdict> AuditSpriteCoherenceAsync(
        SpriteAuditSubject subject,
        GameSpriteBlueprint blueprint,
        CancellationToken cancellationToken = default);

    Task<SpriteCoherenceVerdict> AuditSkillSpriteCoherenceAsync(
        SkillDefinition skill,
        SkillVisualBlueprint visual,
        SkillRarity rarity = SkillRarity.Comum,
        bool isAnomaly = false,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Orquestrador da camada de IA local: monta prompts em camadas, consulta Ollama/llama.cpp com retry,
/// aplica o PowerBudgetValidator e garante fallback determinístico se o modelo estiver offline.
/// </summary>
public sealed class LocalAiContentService : IAiContentService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ILocalLlmClient _llm;
    private readonly PromptRegistry _prompts;
    private readonly AiOptions _options;
    private readonly Random _fallbackRng = new();

    public bool IsAvailable { get; private set; }

    public TwoStepSkillAiOrchestrator CreateTwoStepOrchestrator() =>
        new(_llm, _options);

    public LocalAiContentService(ILocalLlmClient llm, PromptRegistry prompts, AiOptions options)
    {
        _llm = llm;
        _prompts = prompts;
        _options = options;
    }

    public async Task<string> HealthCheckAsync(CancellationToken cancellationToken = default)
    {
        var (ok, detail) = await _llm.CheckHealthAsync(cancellationToken);
        IsAvailable = ok;
        return detail;
    }

    public async Task<GeneratedSkillTreeTier> GenerateSkillTreeTierAsync(
        BaseClassDefinition targetClass,
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        int tier,
        string? parentNodeId,
        CancellationToken cancellationToken = default)
    {
        var (sys, user) = _prompts.BuildSkillTreePrompt(targetClass, birthClass, specializedClass, tier, parentNodeId);
        var targetLevel = Math.Max(1, (tier - 1) * 20);
        var tierMult = 1.0 + ((tier - 1) * 0.12);

        for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
        {
            var json = await _llm.CompleteJsonAsync(sys, user, cancellationToken);
            if (json is null)
                break; // LLM offline -> cai direto para fallback sem atrasar

            try
            {
                var parsed = JsonSerializer.Deserialize<LlmSkillTreeResponse>(json, JsonOptions);
                if (parsed?.Nodes is { Count: > 0 })
                {
                    var validatedNodes = new List<SkillTreeNode>();
                    string? firstNodeId = null;

                    for (var i = 0; i < Math.Min(3, parsed.Nodes.Count); i++)
                    {
                        var raw = parsed.Nodes[i];
                        if (raw.Skill is null) continue;

                        var validated = PowerBudgetValidator.ValidateAndNormalize(raw.Skill, Math.Max(1, raw.RequiredLevel), tierMult);
                        var nodeId = $"{targetClass.Id}_t{tier}_{i + 1}_{Guid.NewGuid():N}"[..24];
                        firstNodeId ??= nodeId;

                        var reqLevel = Math.Clamp(raw.RequiredLevel, targetLevel, Math.Min(100, targetLevel + 18));
                        validatedNodes.Add(new SkillTreeNode
                        {
                            NodeId = nodeId,
                            ClassId = targetClass.Id,
                            Tier = tier,
                            RequiredLevel = reqLevel,
                            ParentNodeId = i == 0 ? parentNodeId : firstNodeId,
                            Skill = validated.Skill
                        });
                    }

                    if (validatedNodes.Count >= 2)
                    {
                        IsAvailable = true;
                        return new GeneratedSkillTreeTier(validatedNodes, GeneratedByLlm: true);
                    }
                }
            }
            catch
            {
                // Retry na próxima iteração
            }
        }

        return new GeneratedSkillTreeTier(BuildFallbackSkillTreeTier(targetClass, birthClass, specializedClass, tier, parentNodeId), GeneratedByLlm: false);
    }

    public async Task<GeneratedItemIdentity> GenerateItemIdentityAsync(
        EquipmentSlot slot,
        ItemRarity rarity,
        int level,
        BaseClassDefinition? birthClass,
        BaseClassDefinition? specializedClass,
        CancellationToken cancellationToken = default)
    {
        var (sys, user) = _prompts.BuildItemEffectPrompt(slot, rarity, level, birthClass, specializedClass);
        var rarityMult = 1.0 + ((int)rarity * 0.10);

        for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
        {
            var json = await _llm.CompleteJsonAsync(sys, user, cancellationToken);
            if (json is null)
                break;

            try
            {
                var parsed = JsonSerializer.Deserialize<LlmItemIdentityResponse>(json, JsonOptions);
                if (parsed is not null && !string.IsNullOrWhiteSpace(parsed.Name) && parsed.GrantedSkill is not null)
                {
                    var validated = PowerBudgetValidator.ValidateAndNormalize(parsed.GrantedSkill, level, rarityMult);
                    var name = parsed.Name.Trim();
                    if (name.Length > 34) name = name[..34];
                    var desc = string.IsNullOrWhiteSpace(parsed.Description)
                        ? $"Relíquia {rarity} imbuída de poder arcano."
                        : parsed.Description.Trim();
                    if (desc.Length > 110) desc = desc[..110];

                    IsAvailable = true;
                    return new GeneratedItemIdentity(name, desc, validated.Skill, GeneratedByLlm: true);
                }
            }
            catch
            {
                // Retry
            }
        }

        // Fallback determinístico balanceado
        var fallbackItem = ProceduralItemGenerator.RollLootDrop(level, _fallbackRng);
        var fallbackSkill = fallbackItem.GrantedSkill ?? new SkillDefinition
        {
            Id = $"itm_fallback_{Guid.NewGuid():N}"[..16],
            Name = "Centelha Eterea",
            Description = "Passiva: 25% de chance ao acertar de adiantar BTA (+120).",
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Element = ElementType.Arcane,
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.PassiveTrigger,
                    TriggerEvent = PassiveTriggerEvent.OnHit,
                    Chance = 0.25,
                    TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 120 }]
                }
            ]
        };

        var validatedFallback = PowerBudgetValidator.ValidateAndNormalize(fallbackSkill, level, rarityMult);
        var titleSuffix = specializedClass is not null ? $" do {specializedClass.Name}" : " Ancestral";
        var baseLabel = EquipmentLoadout.GetSlotLabelPtBr(slot);
        return new GeneratedItemIdentity(
            $"{rarity} {baseLabel}{titleSuffix}",
            $"Relíquia identificada ({rarity}, Lv.{level}) sintonizada à essência de Slopia.",
            validatedFallback.Skill,
            GeneratedByLlm: false);
    }

    public async Task<GeneratedMonsterSkill> GenerateMonsterSkillAsync(
        string monsterName,
        BiomeType biome,
        int level,
        CancellationToken cancellationToken = default)
    {
        var (sys, user) = _prompts.BuildMonsterSkillPrompt(monsterName, biome, level);

        for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
        {
            var json = await _llm.CompleteJsonAsync(sys, user, cancellationToken);
            if (json is null)
                break;

            try
            {
                var parsed = JsonSerializer.Deserialize<LlmMonsterSkillResponse>(json, JsonOptions);
                if (parsed?.Skill is not null)
                {
                    var validated = PowerBudgetValidator.ValidateAndNormalize(parsed.Skill, level, 0.95);
                    IsAvailable = true;
                    return new GeneratedMonsterSkill(validated.Skill, GeneratedByLlm: true);
                }
            }
            catch
            {
                // Retry
            }
        }

        var (skillName, element, status) = biome switch
        {
            BiomeType.Swamp => ("Bafejo Putrido", ElementType.Poison, StatusEffectKind.Poison),
            BiomeType.Desert => ("Onda Escaldante", ElementType.Fire, StatusEffectKind.Burn),
            BiomeType.Forest => ("Investida Selvagem", ElementType.Physical, StatusEffectKind.Slow),
            _ => ("Golpe Brutal", ElementType.Physical, StatusEffectKind.Blind)
        };

        var fallback = new SkillDefinition
        {
            Id = $"mon_fb_{Guid.NewGuid():N}"[..16],
            Name = skillName,
            Description = $"Técnica instintiva de {monsterName}.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = element,
            MpCost = 8 + (level / 2),
            Effects =
            [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.25, Element = element },
                new EffectOperation { Op = EffectOp.ApplyStatus, Status = status, Chance = 0.45, DurationTurns = 2, Potency = 0.12 }
            ]
        };

        var val = PowerBudgetValidator.ValidateAndNormalize(fallback, level, 0.95);
        return new GeneratedMonsterSkill(val.Skill, GeneratedByLlm: false);
    }

    public async Task<GeneratedNpcReply> GenerateNpcReplyAsync(
        string npcName,
        string npcRole,
        string npcPersonality,
        int reputation,
        string worldContext,
        string calculatedPricesSummary,
        IReadOnlyList<string> allowedActions,
        string rawPlayerUtterance,
        CancellationToken cancellationToken = default)
    {
        var (sys, user) = _prompts.BuildNpcDialoguePrompt(
            npcName, npcRole, npcPersonality, reputation, worldContext, calculatedPricesSummary, allowedActions, rawPlayerUtterance);

        for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
        {
            var json = await _llm.CompleteJsonAsync(sys, user, cancellationToken);
            if (json is null)
                break;

            try
            {
                var parsed = JsonSerializer.Deserialize<LlmNpcReplyResponse>(json, JsonOptions);
                if (parsed is not null && !string.IsNullOrWhiteSpace(parsed.Reply))
                {
                    // Guardrail rigoroso: ação DEVE estar na whitelist do servidor!
                    var safeAction = allowedActions.Contains(parsed.Action, StringComparer.OrdinalIgnoreCase)
                        ? parsed.Action
                        : "none";
                    var safeRepDelta = Math.Clamp(parsed.ReputationDelta, -5, 5);
                    var reply = parsed.Reply.Trim();
                    if (reply.Length > 220) reply = reply[..220];

                    IsAvailable = true;
                    return new GeneratedNpcReply(
                        reply,
                        safeAction,
                        safeRepDelta,
                        parsed.MemorySummary ?? string.Empty,
                        GeneratedByLlm: true);
                }
            }
            catch
            {
                // Retry
            }
        }

        var fallbackReply = reputation >= 0
            ? $"Saudações, viajante. Como {npcRole}, posso ajudar no que estiver ao meu alcance em Slopia."
            : "Não tenho muito tempo para você agora. Prove seu valor pela vila primeiro.";

        return new GeneratedNpcReply(fallbackReply, "none", 0, "Interação padrão.", GeneratedByLlm: false);
    }

    public async Task<SpriteCoherenceVerdict> AuditSpriteCoherenceAsync(
        SpriteAuditSubject subject,
        GameSpriteBlueprint blueprint,
        CancellationToken cancellationToken = default)
    {
        // Guardrail semântico determinístico garante que incoerências objetivas nunca passem despercebidas
        var deterministic = SemanticSpriteCoherenceEvaluator.Default.EvaluateSync(subject, blueprint);
        var validArchetypes = SpriteArchetypeCatalog.GetValidArchetypes(subject.Domain);
        var spriteJson = JsonSerializer.Serialize(blueprint, JsonOptions);
        var (sys, user) = _prompts.BuildSpriteCoherencePrompt(subject, spriteJson, validArchetypes);

        for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
        {
            var json = await _llm.CompleteJsonAsync(sys, user, cancellationToken);
            if (json is null)
                break;

            try
            {
                var parsed = JsonSerializer.Deserialize<LlmSpriteCoherenceResponse>(json, JsonOptions);
                if (parsed is not null)
                {
                    IsAvailable = true;
                    return MergeLlmAndDeterministicVerdict(parsed, deterministic, subject.Domain, validArchetypes);
                }
            }
            catch
            {
                // Retry
            }
        }

        return deterministic;
    }

    public async Task<SpriteCoherenceVerdict> AuditSkillSpriteCoherenceAsync(
        SkillDefinition skill,
        SkillVisualBlueprint visual,
        SkillRarity rarity = SkillRarity.Comum,
        bool isAnomaly = false,
        CancellationToken cancellationToken = default)
    {
        var deterministic = SemanticSpriteCoherenceEvaluator.Default.EvaluateSkillSync(skill, visual, rarity, isAnomaly);
        var subject = new SpriteAuditSubject(
            SubjectKey: $"skill:{skill.Id}",
            Domain: SpriteDomain.Skill,
            Name: skill.Name,
            Description: skill.Description,
            Metadata: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["kind"] = skill.Kind.ToString(),
                ["target"] = skill.Target.ToString(),
                ["element"] = skill.Element.ToString(),
                ["rarity"] = rarity.ToString(),
                ["isAnomaly"] = isAnomaly ? "true" : "false",
                ["effects"] = string.Join(", ", skill.Effects.Select(e => e.Op.ToString()))
            });

        var validArchetypes = Enum.GetNames<SkillVisualArchetype>();
        var validMotions = Enum.GetNames<SkillVisualMotion>();
        var validParticles = Enum.GetNames<SkillVisualParticleStyle>();
        var spriteJson = JsonSerializer.Serialize(visual, JsonOptions);
        var (sys, user) = _prompts.BuildSpriteCoherencePrompt(subject, spriteJson, validArchetypes, validMotions, validParticles);

        for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
        {
            var json = await _llm.CompleteJsonAsync(sys, user, cancellationToken);
            if (json is null)
                break;

            try
            {
                var parsed = JsonSerializer.Deserialize<LlmSpriteCoherenceResponse>(json, JsonOptions);
                if (parsed is not null)
                {
                    IsAvailable = true;
                    return MergeLlmAndDeterministicVerdict(parsed, deterministic, SpriteDomain.Skill, validArchetypes, validMotions, validParticles);
                }
            }
            catch
            {
                // Retry
            }
        }

        return deterministic;
    }

    private static SpriteCoherenceVerdict MergeLlmAndDeterministicVerdict(
        LlmSpriteCoherenceResponse llm,
        SpriteCoherenceVerdict deterministic,
        SpriteDomain domain,
        IReadOnlyList<string> validArchetypes,
        IReadOnlyList<string>? validMotions = null,
        IReadOnlyList<string>? validParticles = null)
    {
        var llmIssues = llm.Issues?
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Take(6)
            .ToList() ?? [];

        // A sprite só é considerada coerente se TANTO a IA LLM quanto os guardrails semânticos aprovarem!
        var combinedIssues = new List<string>(deterministic.Issues);
        foreach (var li in llmIssues)
        {
            if (!combinedIssues.Contains(li, StringComparer.OrdinalIgnoreCase))
                combinedIssues.Add($"[IA] {li}");
        }

        var isCoherent = llm.IsCoherent && deterministic.IsCoherent && combinedIssues.Count == 0;
        var llmScore = Math.Clamp(llm.Score, 0.0, 1.0);
        var finalScore = isCoherent
            ? Math.Round(Math.Max(0.80, (llmScore + deterministic.Score) * 0.5), 2)
            : Math.Round(Math.Min(llmScore > 0 ? llmScore : 0.45, deterministic.Score), 2);

        static string? MatchWhitelist(string? candidate, IReadOnlyList<string>? whitelist)
        {
            if (string.IsNullOrWhiteSpace(candidate) || whitelist is null)
                return null;
            return whitelist.FirstOrDefault(w => w.Equals(candidate.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        static string? CleanHex(string? hex) =>
            !string.IsNullOrWhiteSpace(hex) && hex.Trim().Length == 7 && hex.Trim()[0] == '#' &&
            int.TryParse(hex.Trim().AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)
                ? hex.Trim().ToUpperInvariant()
                : null;

        // Se o guardrail determinístico já determinou a correção exata, prioriza a correção determinística; senão usa a sugestão validada do LLM
        var sugArch = deterministic.SuggestedArchetype ?? MatchWhitelist(llm.SuggestedArchetype, validArchetypes);
        var sugMotion = deterministic.SuggestedMotion ?? MatchWhitelist(llm.SuggestedMotion, validMotions);
        var sugParticle = deterministic.SuggestedParticleStyle ?? MatchWhitelist(llm.SuggestedParticleStyle, validParticles);
        var sugPri = deterministic.SuggestedPrimaryColorHex ?? CleanHex(llm.SuggestedPrimaryColorHex);
        var sugSec = deterministic.SuggestedSecondaryColorHex ?? CleanHex(llm.SuggestedSecondaryColorHex);
        var sugAcc = deterministic.SuggestedAccentColorHex ?? CleanHex(llm.SuggestedAccentColorHex);
        var sugStyle = deterministic.SuggestedStyleTag ?? (string.IsNullOrWhiteSpace(llm.SuggestedStyleTag) ? null : llm.SuggestedStyleTag.Trim());

        var reasoning = !string.IsNullOrWhiteSpace(llm.Reasoning)
            ? llm.Reasoning.Trim()
            : deterministic.Reasoning;
        if (reasoning.Length > 220)
            reasoning = reasoning[..220];

        return new SpriteCoherenceVerdict(
            IsCoherent: isCoherent,
            Score: finalScore,
            Issues: combinedIssues,
            SuggestedArchetype: sugArch,
            SuggestedMotion: sugMotion,
            SuggestedParticleStyle: sugParticle,
            SuggestedPrimaryColorHex: sugPri,
            SuggestedSecondaryColorHex: sugSec,
            SuggestedAccentColorHex: sugAcc,
            SuggestedStyleTag: sugStyle,
            Reasoning: reasoning,
            EvaluatedByLlm: true);
    }

    private static List<SkillTreeNode> BuildFallbackSkillTreeTier(
        BaseClassDefinition targetClass,
        BaseClassDefinition birthClass,
        BaseClassDefinition specializedClass,
        int tier,
        string? parentNodeId)
    {
        var reqBase = Math.Max(1, (tier - 1) * 20);
        var primaryStat = targetClass.PrimaryStats.FirstOrDefault();
        var elem = targetClass.PreferredElements.FirstOrDefault();
        var isMagical = primaryStat is StatKind.Mag or StatKind.Spr;
        var dmgType = isMagical ? DamageType.Magical : DamageType.Physical;

        var id1 = $"{targetClass.Id}_t{tier}_n1";
        var id2 = $"{targetClass.Id}_t{tier}_n2";
        var id3 = $"{targetClass.Id}_t{tier}_n3";

        var s1 = PowerBudgetValidator.ValidateAndNormalize(new SkillDefinition
        {
            Id = $"{targetClass.Id}_t{tier}_ataque",
            Name = $"Golpe {targetClass.Name} T{tier}",
            Description = $"Técnica avançada de Patamar {tier} da classe {targetClass.Name}.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = elem,
            MpCost = 10 + (tier * 5),
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = primaryStat, Multiplier = 1.45 + (tier * 0.15), DamageType = dmgType, Element = elem }]
        }, reqBase, 1.0 + (tier * 0.1)).Skill;

        var s2 = PowerBudgetValidator.ValidateAndNormalize(new SkillDefinition
        {
            Id = $"{targetClass.Id}_t{tier}_area",
            Name = $"Onda {targetClass.Name} T{tier}",
            Description = $"Impacto em área de Patamar {tier} ({elem}).",
            Kind = SkillKind.Active,
            Target = SkillTarget.AllEnemies,
            Element = elem,
            MpCost = 14 + (tier * 6),
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = primaryStat, Multiplier = 1.15 + (tier * 0.10), DamageType = dmgType, Element = elem }]
        }, reqBase + 4, 1.0 + (tier * 0.1)).Skill;

        var synergyName = birthClass.Id == specializedClass.Id
            ? $"Maestria Pura T{tier}"
            : $"Sinergia {birthClass.Name}/{specializedClass.Name} T{tier}";

        var s3 = PowerBudgetValidator.ValidateAndNormalize(new SkillDefinition
        {
            Id = $"{targetClass.Id}_t{tier}_sinergia",
            Name = synergyName.Length > 30 ? synergyName[..30] : synergyName,
            Description = "Passiva de sinergia: 30% de chance ao acertar de adiantar BTA (+180).",
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Element = elem,
            Effects =
            [
                new EffectOperation
                {
                    Op = EffectOp.PassiveTrigger,
                    TriggerEvent = PassiveTriggerEvent.OnHit,
                    Chance = 0.30,
                    TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 180 }]
                }
            ]
        }, reqBase + 8, 1.0 + (tier * 0.1)).Skill;

        return
        [
            new SkillTreeNode { NodeId = id1, ClassId = targetClass.Id, Tier = tier, RequiredLevel = reqBase, ParentNodeId = parentNodeId, Skill = s1 },
            new SkillTreeNode { NodeId = id2, ClassId = targetClass.Id, Tier = tier, RequiredLevel = Math.Min(100, reqBase + 4), ParentNodeId = id1, Skill = s2 },
            new SkillTreeNode { NodeId = id3, ClassId = targetClass.Id, Tier = tier, RequiredLevel = Math.Min(100, reqBase + 8), ParentNodeId = id1, Skill = s3 }
        ];
    }

    private sealed class LlmSkillTreeResponse
    {
        public List<LlmSkillNodeDto>? Nodes { get; set; }
    }

    private sealed class LlmSkillNodeDto
    {
        public string? NodeId { get; set; }
        public int RequiredLevel { get; set; }
        public string? ParentNodeId { get; set; }
        public SkillDefinition? Skill { get; set; }
    }

    private sealed class LlmItemIdentityResponse
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
        public SkillDefinition? GrantedSkill { get; set; }
    }

    private sealed class LlmMonsterSkillResponse
    {
        public SkillDefinition? Skill { get; set; }
    }

    private sealed class LlmNpcReplyResponse
    {
        public string? Reply { get; set; }
        public string Action { get; set; } = "none";
        public int ReputationDelta { get; set; }
        public string? MemorySummary { get; set; }
    }

    private sealed class LlmSpriteCoherenceResponse
    {
        public bool IsCoherent { get; set; } = true;
        public double Score { get; set; } = 0.9;
        public List<string>? Issues { get; set; }
        public string? SuggestedArchetype { get; set; }
        public string? SuggestedMotion { get; set; }
        public string? SuggestedParticleStyle { get; set; }
        public string? SuggestedPrimaryColorHex { get; set; }
        public string? SuggestedSecondaryColorHex { get; set; }
        public string? SuggestedAccentColorHex { get; set; }
        public string? SuggestedStyleTag { get; set; }
        public string? Reasoning { get; set; }
    }
}
