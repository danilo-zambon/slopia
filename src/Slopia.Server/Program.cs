using System.Diagnostics;
using System.Net;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Server;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var dataDir = ResolveDataDirectory();
        var defaultPakPath = Path.Combine(dataDir, "bundles", "world_v1.pak");
        var initialContent = args.Contains("--from-pak", StringComparer.OrdinalIgnoreCase) && File.Exists(defaultPakPath)
            ? ContentBundleCompiler.LoadFromBundleBytes(await File.ReadAllBytesAsync(defaultPakPath))
            : ContentBundleCompiler.LoadFromDirectory(dataDir);
        var contentStore = new HotReloadContentStore(initialContent);
        using var liveWatcher = new LiveBundleReloadWatcher(contentStore, Path.Combine(dataDir, "bundles"));
        using var killSwitch = new LiveSkillKillSwitch(Path.Combine(dataDir, "balance", "disabled_skills.json"), enableFileWatcher: true);
        var worldLoop = new AuthoritativeWorldLoop(contentStore, skillKillSwitch: killSwitch);
        if (bool.TryParse(Environment.GetEnvironmentVariable("SLOPIA_ENABLE_PVP"), out var envPvp))
            worldLoop.PvpFeatureFlagOverride = envPvp;

        // Mundo Infinito por Seed (WorldGen v3 — padrão): streaming de Macro-Regiões 256×256 sem costura!
        // Use --seed <numero_ou_texto> ou SLOPIA_WORLD_SEED para gerar qualquer seed; --baked-v2 para modo fixo legado.
        var useLegacyBakedV2 = args.Contains("--baked-v2", StringComparer.OrdinalIgnoreCase);
        var bakedWorldPath = Path.Combine(dataDir, "world", "baked_world_v2.slopiamap");
        if (useLegacyBakedV2 && File.Exists(bakedWorldPath))
        {
            var bakedDoc = Slopia.Simulation.WorldGen.BakedWorldDocument.LoadFromFile(bakedWorldPath, worldLoop.Grid);
            worldLoop.LoadBakedWorldDocument(bakedDoc);
            worldLoop.PopulateTrainingAndTradeWorldEntities();
            Console.WriteLine($"[Slopia.Server] Mapa fixo legado carregado: {bakedWorldPath} | Seed={bakedDoc.Seed} | Cidades={bakedDoc.Cities.Count} | Hunts={bakedDoc.Hunts.Count} | Dungeons={bakedDoc.Dungeons.Count}");
        }
        else if (initialContent.WorldGenV3.Enabled)
        {
            var resolvedSeed = ResolveAndPersistWorldSeed(args, initialContent.WorldGenV3.DefaultWorldSeed);
            var originRegion = worldLoop.EnableInfiniteWorldV3(resolvedSeed);
            Console.WriteLine($"[Slopia.Server] Mundo Infinito por Seed (WorldGen v3) ativo | Seed={resolvedSeed} | Capital={originRegion.City.Name} | Regiao(0,0): {originRegion.Hunts.Count} Hunts Grandes, {originRegion.Dungeons.Count} Dungeon(s), {originRegion.Waystones.Count} Waystones");
        }
        else
        {
            StarterRegionMapBuilder.PopulateStarterRegion(worldLoop.Grid);
            worldLoop.PopulateTrainingAndTradeWorldEntities();
            worldLoop.SpawnMonsterFromTemplate("feral_stalker", new TileCoord(9, -1, 0));
            worldLoop.SpawnMonsterFromTemplate("feral_stalker", new TileCoord(11, 3, 0));
            worldLoop.SpawnMonsterFromTemplate("cinder_acolyte", new TileCoord(-9, 2, 0));
            worldLoop.SpawnMonsterFromTemplate("ruin_sentinel", new TileCoord(19, 0, 0));
            worldLoop.SpawnMonsterFromTemplate("umbral_broodmother", new TileCoord(25, 3, -1));
        }

        if (args.Contains("--self-check", StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"[Slopia.Server] Self-check OK | TickRate=20Hz | ContentHash={initialContent.ContentHash[..12]} | Sources={initialContent.PowerSources.Count} | Skills={initialContent.Skills.Count}");
            return 0;
        }

        // Overlay local opcional de nomes (data/i18n/pt-BR.local.json, ignorado pelo Git):
        // só afeta textos exibidos na máquina local (balões de fala/logs) sem alterar o bundle público.
        var localOverlayCount = initialContent.Glossary.TryLoadLocalOverlayFromDirectory(dataDir);
        if (localOverlayCount > 0)
            Console.WriteLine($"[Slopia.Server] Overlay local de i18n ativo ({localOverlayCount} entradas locais carregadas).");

        var dbPath = Environment.GetEnvironmentVariable("SLOPIA_DB_PATH") ?? Path.Combine("worlds", "realtime", "slopia.db");
        await using var accountStore = new RelationalAccountStore(dbPath);
        await accountStore.SyncSkillScopeRegistryAsync(initialContent.Skills.Values.ToList());

        var port = int.TryParse(Environment.GetEnvironmentVariable("SLOPIA_PORT"), out var envPort) ? envPort : 7171;
        await using var tcp = new TcpRealtimeServer(IPAddress.Any, port, worldLoop, accountStore);
        tcp.StartAcceptLoop();
        Console.WriteLine($"[Slopia.Server] Rodando a 20 Hz em 0.0.0.0:{tcp.Port} (Zero IA em runtime | Bundle {initialContent.ContentHash[..12]})");

        using var shutdownCts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            shutdownCts.Cancel();
        };

        var tickIntervalTicks = (long)Math.Round(Stopwatch.Frequency * 0.05); // 50.0 ms exatos (20 Hz sem drift)
        var nextTickAt = Stopwatch.GetTimestamp() + tickIntervalTicks;
        try
        {
            while (!shutdownCts.IsCancellationRequested)
            {
                var remainingTicks = nextTickAt - Stopwatch.GetTimestamp();
                if (remainingTicks > 0)
                {
                    var remainingMs = (remainingTicks * 1000.0) / Stopwatch.Frequency;
                    if (remainingMs > 18.0)
                    {
                        await Task.Delay((int)(remainingMs - 16.0), shutdownCts.Token);
                        continue;
                    }

                    if (remainingMs > 2.0)
                    {
                        Thread.Sleep(1);
                        continue;
                    }

                    Thread.SpinWait(64);
                    continue;
                }

                // Avança alvo em passos fixos de 50ms; evita espiral caso haja pausa externa prolongada
                nextTickAt += tickIntervalTicks;
                var nowTs = Stopwatch.GetTimestamp();
                if (nowTs - nextTickAt > tickIntervalTicks * 4)
                    nextTickAt = nowTs + tickIntervalTicks;

                var outbox = worldLoop.StepSingleTick();
                if (outbox.Count > 0)
                    await tcp.DispatchTickOutboxAsync(outbox, shutdownCts.Token);

                // Checkpoint assíncrono automático a cada 30 segundos (600 ticks a 20 Hz)
                if (worldLoop.CurrentTick > 0 && worldLoop.CurrentTick % 600 == 0)
                {
                    foreach (var snap in worldLoop.CaptureAllOnlineCharacterSnapshots())
                        accountStore.EnqueueFullCharacterCheckpoint(snap);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            foreach (var snap in worldLoop.CaptureAllOnlineCharacterSnapshots())
                accountStore.EnqueueFullCharacterCheckpoint(snap);
        }

        return 0;
    }

    private static ulong ResolveAndPersistWorldSeed(string[] args, ulong defaultSeed)
    {
        string? explicitSeed = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--seed", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                explicitSeed = args[i + 1];
                break;
            }
            if (args[i].StartsWith("--seed=", StringComparison.OrdinalIgnoreCase))
            {
                explicitSeed = args[i][7..];
                break;
            }
        }

        explicitSeed ??= Environment.GetEnvironmentVariable("SLOPIA_WORLD_SEED");
        var seedFile = Path.Combine("worlds", "realtime", "world_seed.txt");

        if (!string.IsNullOrWhiteSpace(explicitSeed))
        {
            var parsed = Slopia.Simulation.WorldGen.GlobalWorldNoiseField.ParseOrHashSeed(explicitSeed, defaultSeed);
            if (!args.Contains("--self-check", StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var dir = Path.GetDirectoryName(Path.GetFullPath(seedFile));
                    if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(seedFile, parsed.ToString());
                }
                catch { }
            }
            return parsed;
        }

        if (File.Exists(seedFile))
        {
            try
            {
                var saved = File.ReadAllText(seedFile).Trim();
                if (!string.IsNullOrWhiteSpace(saved))
                    return Slopia.Simulation.WorldGen.GlobalWorldNoiseField.ParseOrHashSeed(saved, defaultSeed);
            }
            catch { }
        }

        var finalSeed = defaultSeed == 0 ? 348078629001UL : defaultSeed;
        if (!args.Contains("--self-check", StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(seedFile));
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(seedFile, finalSeed.ToString());
            }
            catch { }
        }
        return finalSeed;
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
