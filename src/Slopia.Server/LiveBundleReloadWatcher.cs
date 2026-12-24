using Slopia.Content;

namespace Slopia.Server;

/// <summary>
/// Observador de pacotes live (.pak) fora do tick loop de 20 Hz:
/// - Lê, descomprime (Brotli), valida integridade SHA-256 e valida todos os schemas em thread de background;
/// - Prepara o snapshot imutável em HotReloadContentStore.StageBundleBytes(...);
/// - O AuthoritativeWorldLoop comita a troca atomicamente em O(1) na fronteira do próximo tick sem derrubar sessões TCP.
/// </summary>
public sealed class LiveBundleReloadWatcher : IDisposable
{
    private readonly HotReloadContentStore _contentStore;
    private readonly string _bundleDirectory;
    private readonly FileSystemWatcher? _watcher;
    private readonly Lock _stageLock = new();
    private string _lastStagedHash;

    public int SuccessfulStagedCount { get; private set; }
    public int RejectedBundleCount { get; private set; }
    public string? LastError { get; private set; }

    public LiveBundleReloadWatcher(HotReloadContentStore contentStore, string bundleDirectory, bool enableFileSystemWatcher = true)
    {
        _contentStore = contentStore ?? throw new ArgumentNullException(nameof(contentStore));
        _bundleDirectory = Path.GetFullPath(bundleDirectory);
        _lastStagedHash = contentStore.Current.ContentHash;

        Directory.CreateDirectory(_bundleDirectory);

        if (enableFileSystemWatcher)
        {
            _watcher = new FileSystemWatcher(_bundleDirectory, "*.pak")
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                EnableRaisingEvents = true
            };
            _watcher.Created += OnPakFileTouched;
            _watcher.Changed += OnPakFileTouched;
            _watcher.Renamed += OnPakFileRenamed;
        }
    }

    public bool TryStagePakFile(string pakFilePath, out ImmutableWorldContent? stagedContent, out string? error)
    {
        stagedContent = null;
        error = null;

        try
        {
            if (!File.Exists(pakFilePath))
            {
                error = $"Bundle .pak não encontrado: {pakFilePath}";
                RejectedBundleCount++;
                LastError = error;
                return false;
            }

            var pakBytes = ReadFileWithRetry(pakFilePath);
            lock (_stageLock)
            {
                var candidate = _contentStore.StageBundleBytes(pakBytes);
                if (string.Equals(candidate.ContentHash, _lastStagedHash, StringComparison.Ordinal))
                {
                    stagedContent = candidate;
                    return false;
                }

                _lastStagedHash = candidate.ContentHash;
                SuccessfulStagedCount++;
                LastError = null;
                stagedContent = candidate;
                return true;
            }
        }
        catch (Exception ex)
        {
            RejectedBundleCount++;
            LastError = ex.Message;
            error = ex.Message;
            return false;
        }
    }

    private void OnPakFileTouched(object sender, FileSystemEventArgs e) =>
        _ = TryStagePakFile(e.FullPath, out _, out _);

    private void OnPakFileRenamed(object sender, RenamedEventArgs e) =>
        _ = TryStagePakFile(e.FullPath, out _, out _);

    private static byte[] ReadFileWithRetry(string path)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var buf = new byte[fs.Length];
                fs.ReadExactly(buf);
                return buf;
            }
            catch (IOException) when (attempt < 3)
            {
                Thread.Sleep(25);
            }
        }

        return File.ReadAllBytes(path);
    }

    public void Dispose()
    {
        _watcher?.Dispose();
    }
}
