using System.Text.RegularExpressions;

namespace Slopia.Content;

/// <summary>
/// Catálogo imutável de Glossário & i18n do universo.
/// Centraliza 100% dos termos exibidos ao jogador e expande tokens {{term.*}} recursivamente (máx. 3 níveis).
/// </summary>
public sealed partial class GlossaryCatalog
{
    [GeneratedRegex(@"\{\{([a-zA-Z0-9_.-]+)\}\}", RegexOptions.Compiled)]
    private static partial Regex TokenRegex();

    public string Locale { get; }
    private readonly Dictionary<string, string> _entries;

    public GlossaryCatalog(string locale, IReadOnlyDictionary<string, string> rawEntries)
    {
        Locale = string.IsNullOrWhiteSpace(locale) ? "pt-BR" : locale;
        _entries = new Dictionary<string, string>(rawEntries, StringComparer.Ordinal);
    }

    public int Count => _entries.Count;
    public IReadOnlyDictionary<string, string> Entries => _entries;

    public bool ContainsKey(string key) => !string.IsNullOrWhiteSpace(key) && _entries.ContainsKey(key);

    public string Resolve(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || !_entries.TryGetValue(key, out var value))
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
            if (!_entries.TryGetValue(tokenKey, out var replacement))
                return $"[[missing:{tokenKey}]]";
            return ExpandTokens(replacement, depth + 1);
        });
    }
}
