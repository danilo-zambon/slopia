using System.Text.Json;
using System.Text.RegularExpressions;

namespace Slopia.Content;

/// <summary>
/// Catálogo imutável de Glossário & i18n do universo.
/// Centraliza 100% dos termos exibidos ao jogador e expande tokens {{term.*}} recursivamente (máx. 3 níveis).
/// Suporta overlay local opcional (data/i18n/&lt;locale&gt;.local.json, ignorado no Git) aplicado apenas em memória
/// sem alterar Entries públicas, ContentHash, ApprovalStudio ou bundles .pak.
/// </summary>
public sealed partial class GlossaryCatalog
{
    [GeneratedRegex(@"\{\{([a-zA-Z0-9_.-]+)\}\}", RegexOptions.Compiled)]
    private static partial Regex TokenRegex();

    public string Locale { get; }
    private readonly Dictionary<string, string> _entries;
    private Dictionary<string, string>? _localOverlay;

    public GlossaryCatalog(string locale, IReadOnlyDictionary<string, string> rawEntries)
    {
        Locale = string.IsNullOrWhiteSpace(locale) ? "pt-BR" : locale;
        _entries = new Dictionary<string, string>(rawEntries, StringComparer.Ordinal);
    }

    public int Count => _entries.Count;
    public IReadOnlyDictionary<string, string> Entries => _entries;
    public bool HasLocalOverlay => _localOverlay is { Count: > 0 };

    public bool ContainsKey(string key) => !string.IsNullOrWhiteSpace(key) && _entries.ContainsKey(key);

    /// <summary>
    /// Aplica um dicionário de sobrescritas locais apenas em memória (nunca altera Entries públicas).
    /// </summary>
    public int ApplyLocalOverlay(IReadOnlyDictionary<string, string>? overlay)
    {
        if (overlay is null || overlay.Count == 0)
        {
            _localOverlay = null;
            return 0;
        }

        _localOverlay = new Dictionary<string, string>(overlay, StringComparer.Ordinal);
        return _localOverlay.Count;
    }

    /// <summary>
    /// Carrega opcionalmente data/i18n/&lt;locale&gt;.local.json caso exista na máquina local.
    /// Pode ser desativado com a variável de ambiente SLOPIA_DISABLE_LOCAL_I18N=true.
    /// </summary>
    public int TryLoadLocalOverlayFromDirectory(string dataDir)
    {
        var disableEnv = Environment.GetEnvironmentVariable("SLOPIA_DISABLE_LOCAL_I18N");
        if (string.Equals(disableEnv, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(disableEnv, "1", StringComparison.Ordinal))
        {
            _localOverlay = null;
            return 0;
        }

        if (string.IsNullOrWhiteSpace(dataDir))
            return 0;

        var overlayPath = Path.Combine(dataDir, "i18n", $"{Locale}.local.json");
        if (!File.Exists(overlayPath))
            return 0;

        try
        {
            var json = File.ReadAllText(overlayPath);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            return ApplyLocalOverlay(parsed);
        }
        catch
        {
            return 0;
        }
    }

    public string Resolve(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return $"[[missing:{key}]]";

        if (_localOverlay is not null && _localOverlay.TryGetValue(key, out var localValue))
            return ExpandTokens(localValue, depth: 0);

        if (!_entries.TryGetValue(key, out var value))
            return $"[[missing:{key}]]";

        return ExpandTokens(value, depth: 0);
    }

    private string ExpandTokens(string text, int depth)
    {
        if (depth >= 3 || !text.Contains("{{", StringComparison.Ordinal))
            return text;

        return TokenRegex().Replace(text, match =>
        {
            var tokenKey = match.Groups[1].Value;
            if (_localOverlay is not null && _localOverlay.TryGetValue(tokenKey, out var localRep))
                return ExpandTokens(localRep, depth + 1);
            if (!_entries.TryGetValue(tokenKey, out var replacement))
                return $"[[missing:{tokenKey}]]";
            return ExpandTokens(replacement, depth + 1);
        });
    }
}
