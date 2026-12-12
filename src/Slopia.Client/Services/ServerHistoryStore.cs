using System.Text.Json;

namespace Slopia.Client.Services;

public sealed record SavedServerEntry(
    string Url,
    string LastUsername,
    DateTimeOffset LastConnectedUtc);

/// <summary>
/// Persiste a lista de servidores recentes do cliente em JSON cross-platform,
/// sempre ordenada pela última entrada (mais recente primeiro).
/// </summary>
public sealed class ServerHistoryStore
{
    private const int MaxEntries = 12;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;
    private List<SavedServerEntry> _entries = [];

    public IReadOnlyList<SavedServerEntry> Entries => _entries;

    public ServerHistoryStore(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            _filePath = customPath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrWhiteSpace(appData))
                appData = AppContext.BaseDirectory;
            _filePath = Path.Combine(appData, "Slopia", "servers.json");
        }

        Load();
    }

    public static string NormalizeServerUrl(string raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(text))
            return "ws://127.0.0.1:5050/ws";

        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            text = "ws://" + text["http://".Length..];
        else if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            text = "wss://" + text["https://".Length..];
        else if (!text.StartsWith("ws://", StringComparison.OrdinalIgnoreCase) &&
                 !text.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
            text = "ws://" + text;

        if (Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            var builder = new UriBuilder(uri);
            if (uri.IsDefaultPort && !text.Contains($":{uri.Port}", StringComparison.Ordinal))
                builder.Port = 5050;
            if (string.IsNullOrWhiteSpace(builder.Path) || builder.Path == "/")
                builder.Path = "/ws";
            return builder.Uri.ToString();
        }

        if (!text.EndsWith("/ws", StringComparison.OrdinalIgnoreCase))
            text = text.TrimEnd('/') + "/ws";
        return text;
    }

    public void RecordSuccessfulConnection(string rawUrl, string username, DateTimeOffset? whenUtc = null)
    {
        var normalized = NormalizeServerUrl(rawUrl);
        var now = whenUtc ?? DateTimeOffset.UtcNow;

        _entries.RemoveAll(e => e.Url.Equals(normalized, StringComparison.OrdinalIgnoreCase));
        _entries.Insert(0, new SavedServerEntry(normalized, username.Trim(), now));
        SortAndTrim();
        Save();
    }

    public void Remove(string url)
    {
        if (_entries.RemoveAll(e => e.Url.Equals(url, StringComparison.OrdinalIgnoreCase)) > 0)
        {
            Save();
        }
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                var parsed = JsonSerializer.Deserialize<List<SavedServerEntry>>(json, JsonOptions);
                if (parsed is not null)
                {
                    _entries = parsed
                        .Where(e => !string.IsNullOrWhiteSpace(e.Url))
                        .ToList();
                }
            }
        }
        catch
        {
            _entries = [];
        }

        if (_entries.Count == 0)
        {
            _entries.Add(new SavedServerEntry("ws://127.0.0.1:5050/ws", string.Empty, DateTimeOffset.MinValue));
        }

        SortAndTrim();
    }

    private void SortAndTrim()
    {
        _entries = _entries
            .OrderByDescending(e => e.LastConnectedUtc)
            .Take(MaxEntries)
            .ToList();
    }

    private void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(_filePath, JsonSerializer.Serialize(_entries, JsonOptions));
        }
        catch
        {
            // Ignora erro de gravação em disco somente-leitura
        }
    }
}
