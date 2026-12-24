using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Slopia.Client.Services;

/// <summary>
/// Pré-carrega SDL2 e OpenAL de forma multiplataforma (Windows/Linux) antes do bootstrap do MonoGame DesktopGL.
/// </summary>
public static class NativeLibraryBootstrap
{
    private static int _initialized;
    private static readonly List<IntPtr> PinnedHandles = [];

    [ModuleInitializer]
    public static void Initialize()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0)
            return;

        try
        {
            var searchDirectories = CollectSearchDirectories();
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                PrependDirectoriesToProcessPath(searchDirectories);

            foreach (var libraryName in GetPlatformLibraries())
                TryPreloadLibrary(libraryName, searchDirectories);
        }
        catch
        {
        }
    }

    private static List<string> CollectSearchDirectories()
    {
        var comparer = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

        var seen = new HashSet<string>(comparer);
        var result = new List<string>();

        void AddIfExists(string? rawDir)
        {
            if (string.IsNullOrWhiteSpace(rawDir))
                return;

            try
            {
                var fullPath = Path.GetFullPath(rawDir.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (Directory.Exists(fullPath) && seen.Add(fullPath))
                    result.Add(fullPath);
            }
            catch
            {
            }
        }

        if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string nativeDirs &&
            !string.IsNullOrWhiteSpace(nativeDirs))
        {
            foreach (var entry in nativeDirs.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                AddIfExists(entry);
        }

        var baseDir = AppContext.BaseDirectory;
        string[] rids = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ["win-x64"] : ["linux-x64"];

        foreach (var root in new[] { baseDir, Path.Combine(baseDir, "arquivos") })
        {
            AddIfExists(root);
            foreach (var rid in rids)
                AddIfExists(Path.Combine(root, "runtimes", rid, "native"));
        }

        return result;
    }

    private static void TryPreloadLibrary(string libraryName, IReadOnlyList<string> searchDirectories)
    {
        foreach (var dir in searchDirectories)
        {
            var candidate = Path.Combine(dir, libraryName);
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle) && handle != IntPtr.Zero)
            {
                PinnedHandles.Add(handle);
                return;
            }
        }

        if (NativeLibrary.TryLoad(libraryName, typeof(NativeLibraryBootstrap).Assembly, null, out var runtimeHandle) &&
            runtimeHandle != IntPtr.Zero)
        {
            PinnedHandles.Add(runtimeHandle);
        }
    }

    private static void PrependDirectoriesToProcessPath(IReadOnlyList<string> directories)
    {
        if (directories.Count == 0)
            return;

        var currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var prefix = string.Join(Path.PathSeparator, directories);
        var updated = string.IsNullOrEmpty(currentPath) ? prefix : $"{prefix}{Path.PathSeparator}{currentPath}";
        Environment.SetEnvironmentVariable("PATH", updated, EnvironmentVariableTarget.Process);
    }

    private static string[] GetPlatformLibraries()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return ["SDL2.dll", "openal.dll", "soft_oal.dll"];

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return ["libSDL2-2.0.0.dylib", "libopenal.dylib"];

        return ["libSDL2-2.0.so.0", "libopenal.so", "libopenal.so.1"];
    }
}
