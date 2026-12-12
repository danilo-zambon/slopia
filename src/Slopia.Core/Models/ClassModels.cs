using Slopia.Core.Effects;

namespace Slopia.Core.Models;

public sealed class SkillTreeNode
{
    public required string NodeId { get; init; }
    public required string ClassId { get; init; }
    public int Tier { get; init; } = 1;
    public int RequiredLevel { get; init; } = 1;
    public string? ParentNodeId { get; init; }
    public required SkillDefinition Skill { get; init; }

    // Metadados da teia ramificada 10×10 (200 nós): raridade, níveis de evolução, múltiplos pais, força e anomalias ultra-raras
    public SkillRarity Rarity { get; init; } = SkillRarity.Comum;
    public int MaxRank { get; init; } = 5;
    public int TreeSlot { get; init; }
    public int BranchIndex { get; init; }
    public int RowIndex { get; init; }
    public string BranchName { get; init; } = string.Empty;
    public string InspirationTag { get; init; } = string.Empty;
    public string IconSymbol { get; init; } = "*";
    public List<string>? ParentNodeIds { get; init; }
    public int PowerRating { get; init; }
    public int ComplexityRating { get; init; }
    public bool IsRareAnomaly { get; init; }
    public bool IsSignatureSkill { get; init; }

    public IEnumerable<string> GetEffectiveParentIds()
    {
        if (ParentNodeIds is { Count: > 0 })
            return ParentNodeIds;
        if (!string.IsNullOrWhiteSpace(ParentNodeId))
            return [ParentNodeId];
        return [];
    }
}

public sealed class BaseClassDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Archetype { get; init; }
    public required string Lore { get; init; }
    public string UniqueMechanic { get; init; } = string.Empty;
    public string ResourceName { get; init; } = "Energia";
    public List<string> UniqueMechanics { get; init; } = [];
    public List<StatKind> PrimaryStats { get; init; } = [];
    public List<ElementType> PreferredElements { get; init; } = [];
    public List<string> PreferredWeapons { get; init; } = [];
    public List<string> ThematicKeywords { get; init; } = [];
    public List<string> ForbiddenThemes { get; init; } = [];
    public List<SkillTreeNode> StarterTree { get; init; } = [];
}

public sealed class CapturedCompanion
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public char Glyph { get; init; } = '&';
    public int Level { get; init; } = 1;
    public ElementType Element { get; init; } = ElementType.Physical;
    public CaptureMode Mode { get; init; } = CaptureMode.Beast;
    public string SignatureSkillName { get; init; } = "Investida Feroz";
}

public sealed record ClassSummaryDto(
    string Id,
    string Name,
    string Archetype,
    string Lore,
    string PrimaryStatsLabel,
    string UniqueMechanic = "",
    string ResourceName = "Energia",
    List<string>? UniqueMechanics = null);
