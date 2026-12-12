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

    // Metadados Hero Siege: níveis de upgrade (0/MaxRank), caminho visual (5 colunas × 20 linhas × 2 árvores = 200 nós)
    public int MaxRank { get; init; } = 5;
    public int TreeSlot { get; init; }
    public int BranchIndex { get; init; }
    public int RowIndex { get; init; }
    public string BranchName { get; init; } = string.Empty;
    public string InspirationTag { get; init; } = string.Empty;
    public string IconSymbol { get; init; } = "*";
}

public sealed class BaseClassDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Archetype { get; init; }
    public required string Lore { get; init; }
    public List<StatKind> PrimaryStats { get; init; } = [];
    public List<ElementType> PreferredElements { get; init; } = [];
    public List<string> PreferredWeapons { get; init; } = [];
    public List<string> ThematicKeywords { get; init; } = [];
    public List<string> ForbiddenThemes { get; init; } = [];
    public List<SkillTreeNode> StarterTree { get; init; } = [];
}

public sealed record ClassSummaryDto(
    string Id,
    string Name,
    string Archetype,
    string Lore,
    string PrimaryStatsLabel);
