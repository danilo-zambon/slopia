using System.Text.Json;
using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Classes;

/// <summary>
/// Catálogo data-driven das 24 classes únicas de Slopia (carregado de data/classes/classes.json).
/// </summary>
public sealed class ClassCatalog
{
    private readonly Dictionary<string, BaseClassDefinition> _byId;
    public IReadOnlyList<BaseClassDefinition> All { get; }

    public ClassCatalog(IEnumerable<BaseClassDefinition> classes)
    {
        var list = classes.ToList();
        if (list.Count == 0)
            throw new InvalidOperationException("Catálogo de classes não pode ser vazio.");

        All = list;
        _byId = list.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var cls in All)
        {
            for (var i = 0; i < cls.StarterTree.Count; i++)
            {
                var node = cls.StarterTree[i];
                node.Skill.Visual ??= SkillVisualBlueprintGenerator.GenerateForSkillOrNull(
                    node.Skill,
                    extraSeed: unchecked(cls.Id.GetHashCode(StringComparison.OrdinalIgnoreCase) ^ (i * 397)),
                    rarity: node.Rarity,
                    isSignature: true);
            }
        }
    }

    public BaseClassDefinition GetRequired(string id) =>
        _byId.TryGetValue(id, out var def) ? def : All[0];

    public bool TryGet(string id, out BaseClassDefinition? def) =>
        _byId.TryGetValue(id, out def);

    public BaseClassDefinition RollRandomBirthClass(Random rng, string? excludeClassId = null)
    {
        if (!string.IsNullOrWhiteSpace(excludeClassId) && All.Count > 1)
        {
            var candidates = All
                .Where(c => !c.Id.Equals(excludeClassId, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (candidates.Count > 0)
                return candidates[rng.Next(candidates.Count)];
        }

        return All[rng.Next(All.Count)];
    }

    public List<ClassSummaryDto> ToSummaries() =>
        All.Select(c => new ClassSummaryDto(
            c.Id,
            c.Name,
            c.Archetype,
            c.Lore,
            string.Join("/", c.PrimaryStats.Select(PtBrLabels.FormatStat)),
            c.UniqueMechanic,
            c.ResourceName,
            c.UniqueMechanics)).ToList();

    public static ClassCatalog LoadFromFile(string jsonPath)
    {
        var json = File.ReadAllText(jsonPath);
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };
        var items = JsonSerializer.Deserialize<List<BaseClassDefinition>>(json, options)
            ?? throw new InvalidOperationException($"Falha ao ler catálogo de classes em '{jsonPath}'.");

        return new ClassCatalog(items);
    }

    public static ClassCatalog LoadDefault()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "arquivos", "data", "classes", "classes.json"),
            Path.Combine(AppContext.BaseDirectory, "data", "classes", "classes.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "arquivos", "data", "classes", "classes.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "data", "classes", "classes.json"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "classes", "classes.json"))
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
                return LoadFromFile(path);
        }

        throw new FileNotFoundException("Não foi possível localizar data/classes/classes.json.");
    }
}
