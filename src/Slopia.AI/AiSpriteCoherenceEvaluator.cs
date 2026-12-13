using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

namespace Slopia.AI;

/// <summary>
/// Adaptador que conecta o pipeline universal de coerência de sprites (SpriteCoherencePipeline)
/// ao serviço de IA Local (Ollama / llama.cpp + fallback semântico determinístico).
/// </summary>
public sealed class AiSpriteCoherenceEvaluator : ISpriteCoherenceEvaluator
{
    private readonly IAiContentService _ai;

    public AiSpriteCoherenceEvaluator(IAiContentService ai)
    {
        _ai = ai;
    }

    public Task<SpriteCoherenceVerdict> EvaluateAsync(
        SpriteAuditSubject subject,
        GameSpriteBlueprint blueprint,
        CancellationToken ct = default)
        => _ai.AuditSpriteCoherenceAsync(subject, blueprint, ct);

    public Task<SpriteCoherenceVerdict> EvaluateSkillAsync(
        SkillDefinition skill,
        SkillVisualBlueprint visual,
        SkillRarity rarity = SkillRarity.Comum,
        bool isAnomaly = false,
        CancellationToken ct = default)
        => _ai.AuditSkillSpriteCoherenceAsync(skill, visual, rarity, isAnomaly, ct);
}
