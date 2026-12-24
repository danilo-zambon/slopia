using System.Net;
using Slopia.Content;

namespace Slopia.Server;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var dataDir = ResolveDataDirectory();
        var initialContent = ContentBundleCompiler.LoadFromDirectory(dataDir);
        var contentStore = new HotReloadContentStore(initialContent);
        var worldLoop = new AuthoritativeWorldLoop(contentStore);

        if (args.Contains("--self-check", StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"[Slopia.Server] Self-check OK | TickRate=20Hz | ContentHash={initialContent.ContentHash[..12]} | Sources={initialContent.PowerSources.Count} | Skills={initialContent.Skills.Count}");
            return 0;
        }

        var port = int.TryParse(Environment.GetEnvironmentVariable("SLOPIA_PORT"), out var envPort) ? envPort : 7171;
        await using var tcp = new TcpRealtimeServer(IPAddress.Loopback, port, worldLoop);
        tcp.Start();
        Console.WriteLine($"[Slopia.Server] Rodando a 20 Hz em 127.0.0.1:{tcp.Port} (Zero IA em runtime | Bundle {initialContent.ContentHash[..12]})");

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        while (await timer.WaitForNextTickAsync())
        {
            _ = worldLoop.StepSingleTick();
        }

        return 0;
    }

    public static string ResolveDataDirectory()
    {
        string[] roots = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
        foreach (var root in roots)
        {
            var dir = new DirectoryInfo(root);
            for (var i = 0; i < 6 && dir is not null; i++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "data");
                if (File.Exists(Path.Combine(candidate, "i18n", "pt-BR.json")))
                    return candidate;
            }
        }

        throw new DirectoryNotFoundException("Diretório 'data/' com 'i18n/pt-BR.json' não localizado.");
    }
}
