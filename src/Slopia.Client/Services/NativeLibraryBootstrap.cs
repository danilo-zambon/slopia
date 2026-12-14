using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Slopia.Client.Services;

/// <summary>
/// Garante que as bibliotecas nativas do MonoGame DesktopGL (SDL2 e OpenAL) sejam
/// pré-carregadas a partir dos diretórios de auto-extração do single-file
/// (<c>NATIVE_DLL_SEARCH_DIRECTORIES</c>) e da pasta <c>arquivos/</c> antes que
/// <c>SadConsole.Game.Create</c> acione <c>MonoGame.Framework.Utilities.FuncLoader</c>.
///
/// Em executáveis publicados com <c>PublishSingleFile=true</c> +
/// <c>IncludeNativeLibrariesForSelfExtract=true</c>, o .NET extrai <c>SDL2.dll</c>
/// para um diretório temporário registrado apenas em <c>NATIVE_DLL_SEARCH_DIRECTORIES</c>,
/// enquanto o <c>FuncLoader</c> do MonoGame chama <c>LoadLibraryW</c>/<c>dlopen</c>
/// diretamente sobre <c>AppContext.BaseDirectory</c>. Pré-carregar via
/// <see cref="NativeLibrary.TryLoad(string, out nint)"/> (e expor os diretórios no
/// <c>PATH</c> do processo no Windows) faz com que o carregador do SO reutilize
/// imediatamente o módulo já carregado, sem qualquer P/Invoke Win32.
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
            {
                PrependDirectoriesToProcessPath(searchDirectories);
            }

            foreach (var libraryName in GetPlatformLibraries())
            {
                TryPreloadLibrary(libraryName, searchDirectories);
            }
        }
        catch
        {
            // Nunca bloqueia a inicialização; o carregador padrão do MonoGame atua como fallback.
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
                var fullPath = Path.GetFullPath(rawDir.Trim());
                var normalized = TrimTrailingSeparators(fullPath);
                if (Directory.Exists(normalized) && seen.Add(normalized))
                {
                    result.Add(normalized);
                }
            }
            catch
            {
                // Ignora caminhos inválidos
            }
        }

        // 1. Diretórios nativos registrados pelo host .NET (inclui extração temporária de single-file)
        if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string nativeDirs &&
            !string.IsNullOrWhiteSpace(nativeDirs))
        {
            foreach (var entry in nativeDirs.Split(
                         Path.PathSeparator,
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                AddIfExists(entry);
            }
        }

        // 2. Diretório da aplicação e pasta organizada 'arquivos/'
        var baseDir = AppContext.BaseDirectory;
        var archDir = Environment.Is64BitProcess ? "x64" : "x86";
        var rids = GetRuntimeIdentifiers();

        string[] roots =
        [
            baseDir,
            Path.Combine(baseDir, "arquivos")
        ];

        foreach (var root in roots)
        {
            AddIfExists(root);
            AddIfExists(Path.Combine(root, archDir));
            foreach (var rid in rids)
            {
                AddIfExists(Path.Combine(root, "runtimes", rid, "native"));
            }
        }

        return result;
    }

    private static void TryPreloadLibrary(string libraryName, IReadOnlyList<string> searchDirectories)
    {
        foreach (var dir in searchDirectories)
        {
            var candidate = Path.Combine(dir, libraryName);
            if (!File.Exists(candidate))
                continue;

            if (NativeLibrary.TryLoad(candidate, out var handle) && handle != IntPtr.Zero)
            {
                PinnedHandles.Add(handle);
                return;
            }
        }

        // Fallback via resolvedor nativo do próprio runtime .NET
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
        var existingEntries = new HashSet<string>(
            currentPath
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(TrimTrailingSeparators),
            StringComparer.OrdinalIgnoreCase);

        var toPrepend = new List<string>();
        foreach (var dir in directories)
        {
            if (!existingEntries.Contains(dir))
            {
                toPrepend.Add(dir);
            }
        }

        if (toPrepend.Count == 0)
            return;

        var prefix = string.Join(Path.PathSeparator, toPrepend);
        var updatedPath = string.IsNullOrEmpty(currentPath)
            ? prefix
            : $"{prefix}{Path.PathSeparator}{currentPath}";

        Environment.SetEnvironmentVariable("PATH", updatedPath, EnvironmentVariableTarget.Process);
    }

    private static string[] GetPlatformLibraries()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return ["SDL2.dll", "openal.dll", "soft_oal.dll"];

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return ["libSDL2-2.0.0.dylib", "libopenal.dylib"];

        return ["libSDL2-2.0.so.0", "libopenal.so", "libopenal.so.1"];
    }

    private static string[] GetRuntimeIdentifiers()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
                return ["win-arm64", "win-x64"];

            return Environment.Is64BitProcess ? ["win-x64"] : ["win-x86"];
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return ["osx", "osx-arm64", "osx-x64"];

        return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? ["linux-arm64", "linux-x64"]
            : ["linux-x64"];
    }

    private static string TrimTrailingSeparators(string path)
    {
        var root = Path.GetPathRoot(path);
        if (!string.IsNullOrEmpty(root) && string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return path;

        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
