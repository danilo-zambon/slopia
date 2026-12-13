using System.Text.Json;
using Slopia.Core.Effects;

namespace Slopia.Core.Classes;

/// <summary>
/// Script dedicado de referências e mecânicas imersivas de uma classe (carregado de data/classes/scripts/{classId}.json).
/// Reúne:
/// - Guia interno de referências do anime/jogo inspirador (para orientar a IA local sem nunca expor o nome na UI)
/// - Regras próprias de Domínio/Arena, Captura/Extração e Papel tático
/// - Habilidades Assinatura (IGUAIS / quase idênticas ao anime/jogo inspirador)
/// - Vocabulário temático para sintetizar habilidades BASEADAS 100% únicas
/// </summary>
public sealed class ClassScriptDefinition
{
    public required string ClassId { get; init; }
    public string RoleSummary { get; init; } = string.Empty;
    public string SchoolLabel { get; init; } = "Marcial";
    public DamageType PrimaryDamageType { get; init; } = DamageType.Physical;
    public CaptureMode CaptureMode { get; init; } = CaptureMode.None;
    public DomainRuleKind DefaultDomainRule { get; init; } = DomainRuleKind.Standard;
    public DomainArenaTheme DefaultArenaTheme { get; init; } = DomainArenaTheme.Arcane;
    public string InternalReferenceGuide { get; init; } = string.Empty;
    public List<ElementType> Elements { get; init; } = [];
    public List<string> Actions { get; init; } = [];
    public List<string> Epithets { get; init; } = [];
    public List<string> Summons { get; init; } = [];
    public List<string> Transforms { get; init; } = [];
    public List<string> Domains { get; init; } = [];
    public List<EffectOp> SignatureOps { get; init; } = [];
    public List<SkillDefinition> SignatureSkills { get; init; } = [];
}

/// <summary>
/// Carrega e mantém em cache todos os scripts individuais de classe de data/classes/scripts/*.json.
/// </summary>
public sealed class ClassScriptRegistry
{
    private static readonly Lazy<ClassScriptRegistry> DefaultInstance = new(LoadDefaultInternal);
    private readonly Dictionary<string, ClassScriptDefinition> _byClassId;

    public static ClassScriptRegistry Default => DefaultInstance.Value;
    public IReadOnlyCollection<ClassScriptDefinition> All => _byClassId.Values;

    public ClassScriptRegistry(IEnumerable<ClassScriptDefinition> scripts)
    {
        _byClassId = scripts.ToDictionary(s => s.ClassId, StringComparer.OrdinalIgnoreCase);
    }

    public bool TryGet(string classId, out ClassScriptDefinition? script) =>
        _byClassId.TryGetValue(classId, out script);

    public ClassScriptDefinition? GetOrNull(string classId) =>
        _byClassId.TryGetValue(classId, out var s) ? s : null;

    public static ClassScriptRegistry LoadFromDirectory(string scriptsDirectory)
    {
        var list = new List<ClassScriptDefinition>();
        if (!Directory.Exists(scriptsDirectory))
            return new ClassScriptRegistry(list);

        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        foreach (var file in Directory.GetFiles(scriptsDirectory, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var json = File.ReadAllText(file);
            var script = JsonSerializer.Deserialize<ClassScriptDefinition>(json, options);
            if (script is not null && !string.IsNullOrWhiteSpace(script.ClassId))
                list.Add(script);
        }

        return new ClassScriptRegistry(list);
    }

    private static ClassScriptRegistry LoadDefaultInternal()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "arquivos", "data", "classes", "scripts"),
            Path.Combine(AppContext.BaseDirectory, "data", "classes", "scripts"),
            Path.Combine(Directory.GetCurrentDirectory(), "arquivos", "data", "classes", "scripts"),
            Path.Combine(Directory.GetCurrentDirectory(), "data", "classes", "scripts"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", "classes", "scripts"))
        };

        foreach (var dir in candidates)
        {
            if (Directory.Exists(dir) && Directory.GetFiles(dir, "*.json").Length > 0)
                return LoadFromDirectory(dir);
        }

        return new ClassScriptRegistry([]);
    }
}
