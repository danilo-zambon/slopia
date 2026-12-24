using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Slopia.Contracts;

namespace Slopia.Content;

/// <summary>
/// Snapshot completo, validado e 100% imutável de todo o conteúdo carregado no mundo.
/// Pode ser trocado atomicamente entre dois ticks sem bloquear nem corromper a simulação.
/// </summary>
public sealed class ImmutableWorldContent
{
    public string ContentHash { get; }
    public int Revision { get; }
    public GlossaryCatalog Glossary { get; }
    public IReadOnlyDictionary<PowerGrade, GradePowerBandDefinition> GradeBands { get; }
    public IReadOnlyDictionary<string, ExhaustGroupDefinition> ExhaustGroups { get; }
    public IReadOnlyDictionary<string, TileMaskDefinition> TileMasks { get; }
    public IReadOnlyDictionary<string, PowerSourceDefinition> PowerSources { get; }
    public IReadOnlyDictionary<string, SpatialSkillDefinition> Skills { get; }
    public IReadOnlyDictionary<string, MonsterTemplateDefinition> Monsters { get; }

    public ImmutableWorldContent(
        string contentHash,
        int revision,
        GlossaryCatalog glossary,
        IReadOnlyList<GradePowerBandDefinition> gradeBands,
        IReadOnlyList<ExhaustGroupDefinition> exhaustGroups,
        IReadOnlyList<TileMaskDefinition> tileMasks,
        IReadOnlyList<PowerSourceDefinition> powerSources,
        IReadOnlyList<SpatialSkillDefinition> skills,
        IReadOnlyList<MonsterTemplateDefinition> monsters)
    {
        ContentHash = contentHash;
        Revision = revision;
        Glossary = glossary;
        GradeBands = gradeBands.ToDictionary(b => b.Grade);
        ExhaustGroups = exhaustGroups.ToDictionary(e => e.Id, StringComparer.Ordinal);
        TileMasks = tileMasks.ToDictionary(m => m.Id, StringComparer.Ordinal);
        PowerSources = powerSources.ToDictionary(p => p.Id, StringComparer.Ordinal);
        Skills = skills.ToDictionary(s => s.Id, StringComparer.Ordinal);
        Monsters = monsters.ToDictionary(m => m.Id, StringComparer.Ordinal);
    }
}

public sealed record PackedBundlePayload(
    string Locale,
    Dictionary<string, string> Glossary,
    List<GradePowerBandDefinition> GradeBands,
    List<ExhaustGroupDefinition> ExhaustGroups,
    List<TileMaskDefinition> TileMasks,
    List<PowerSourceDefinition> PowerSources,
    List<SpatialSkillDefinition> Skills,
    List<MonsterTemplateDefinition> Monsters);

/// <summary>
/// Compilador e leitor de Content Bundles (.pak comprimidos com Brotli + hash SHA-256 determinístico),
/// permitindo publicar conteúdo novo no servidor em execução sem novo deploy.
/// </summary>
public static class ContentBundleCompiler
{
    private static readonly byte[] MagicHeader = "SLPK1"u8.ToArray();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    public static PackedBundlePayload ReadDirectoryPayload(string dataRootDir, string locale = "pt-BR")
    {
        var glossaryPath = Path.Combine(dataRootDir, "i18n", $"{locale}.json");
        var gradeBandsPath = Path.Combine(dataRootDir, "balance", "grade_bands.json");
        var exhaustPath = Path.Combine(dataRootDir, "balance", "exhaust_groups.json");
        var masksPath = Path.Combine(dataRootDir, "combat", "tile_masks.json");
        var sourcesPath = Path.Combine(dataRootDir, "power-sources", "sources.json");

        var glossaryDict = ReadJsonRequired<Dictionary<string, string>>(glossaryPath);
        var gradeBands = ReadJsonRequired<List<GradePowerBandDefinition>>(gradeBandsPath);
        var exhaustGroups = ReadJsonRequired<List<ExhaustGroupDefinition>>(exhaustPath);
        var tileMasks = ReadJsonRequired<List<TileMaskDefinition>>(masksPath);
        var powerSources = ReadJsonRequired<List<PowerSourceDefinition>>(sourcesPath);

        var skills = ReadAllJsonListsInFolder<SpatialSkillDefinition>(Path.Combine(dataRootDir, "skills"));
        var monsters = ReadAllJsonListsInFolder<MonsterTemplateDefinition>(Path.Combine(dataRootDir, "monsters"));

        return new PackedBundlePayload(
            locale,
            glossaryDict,
            gradeBands,
            exhaustGroups,
            tileMasks,
            powerSources,
            skills,
            monsters);
    }

    public static (byte[] PakBytes, string Sha256Hex) CompileBundleBytes(PackedBundlePayload payload)
    {
        var glossary = new GlossaryCatalog(payload.Locale, payload.Glossary);
        var errors = ContentSchemaValidator.ValidateAll(
            glossary,
            payload.GradeBands,
            payload.ExhaustGroups,
            payload.TileMasks,
            payload.PowerSources,
            payload.Skills,
            payload.Monsters);

        if (errors.Count > 0)
        {
            var msg = string.Join("; ", errors.Take(8).Select(e => $"[{e.Category}:{e.ItemId}] {e.Message}"));
            throw new InvalidDataException($"Falha na validação de schema do Content Bundle ({errors.Count} erro(s)): {msg}");
        }

        var canonicalJsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        var hashBytes = SHA256.HashData(canonicalJsonBytes);
        var sha256Hex = Convert.ToHexStringLower(hashBytes);

        using var ms = new MemoryStream();
        ms.Write(MagicHeader);
        ms.Write(hashBytes); // 32 bytes SHA-256

        using (var brotli = new BrotliStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            brotli.Write(canonicalJsonBytes);
        }

        return (ms.ToArray(), sha256Hex);
    }

    public static ImmutableWorldContent LoadFromBundleBytes(ReadOnlySpan<byte> pakBytes, int revision = 1)
    {
        if (pakBytes.Length < MagicHeader.Length + 32)
            throw new InvalidDataException("Arquivo .pak corrompido ou truncado.");

        if (!pakBytes[..MagicHeader.Length].SequenceEqual(MagicHeader))
            throw new InvalidDataException("Assinatura mágica inválida no Content Bundle (.pak).");

        var expectedHash = pakBytes.Slice(MagicHeader.Length, 32).ToArray();
        var compressedSlice = pakBytes[(MagicHeader.Length + 32)..].ToArray();

        using var input = new MemoryStream(compressedSlice);
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        using var decompressed = new MemoryStream();
        brotli.CopyTo(decompressed);

        var jsonBytes = decompressed.ToArray();
        var actualHash = SHA256.HashData(jsonBytes);
        if (!CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
            throw new InvalidDataException("Falha na verificação de integridade SHA-256 do Content Bundle (.pak).");

        var payload = JsonSerializer.Deserialize<PackedBundlePayload>(jsonBytes, JsonOptions)
            ?? throw new InvalidDataException("Payload JSON nulo dentro do Content Bundle.");

        return BuildImmutableSnapshot(payload, Convert.ToHexStringLower(actualHash), revision);
    }

    public static ImmutableWorldContent LoadFromDirectory(string dataRootDir, string locale = "pt-BR", int revision = 1)
    {
        var payload = ReadDirectoryPayload(dataRootDir, locale);
        var (pakBytes, _) = CompileBundleBytes(payload);
        return LoadFromBundleBytes(pakBytes, revision);
    }

    public static ImmutableWorldContent BuildImmutableSnapshot(PackedBundlePayload payload, string hashHex, int revision)
    {
        var glossary = new GlossaryCatalog(payload.Locale, payload.Glossary);
        var errors = ContentSchemaValidator.ValidateAll(
            glossary,
            payload.GradeBands,
            payload.ExhaustGroups,
            payload.TileMasks,
            payload.PowerSources,
            payload.Skills,
            payload.Monsters);

        if (errors.Count > 0)
        {
            var msg = string.Join("; ", errors.Take(8).Select(e => $"[{e.Category}:{e.ItemId}] {e.Message}"));
            throw new InvalidDataException($"Conteúdo inválido ao montar ImmutableWorldContent: {msg}");
        }

        return new ImmutableWorldContent(
            hashHex,
            revision,
            glossary,
            payload.GradeBands,
            payload.ExhaustGroups,
            payload.TileMasks,
            payload.PowerSources,
            payload.Skills,
            payload.Monsters);
    }

    private static T ReadJsonRequired<T>(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Arquivo obrigatório de dados não encontrado: {path}", path);

        var json = File.ReadAllText(path, Encoding.UTF8);
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
            ?? throw new InvalidDataException($"Desserialização retornou nulo para: {path}");
    }

    private static List<T> ReadAllJsonListsInFolder<T>(string folderPath)
    {
        if (!Directory.Exists(folderPath))
            return [];

        var combined = new List<T>();
        foreach (var file in Directory.EnumerateFiles(folderPath, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            var list = ReadJsonRequired<List<T>>(file);
            combined.AddRange(list);
        }
        return combined;
    }
}

/// <summary>
/// Repositório atômico de conteúdo em memória para hot-reload sem restart.
/// Carrega e valida novos pacotes em background e aplica a troca exclusivamente na fronteira entre ticks.
/// </summary>
public sealed class HotReloadContentStore
{
    private ImmutableWorldContent _current;
    private ImmutableWorldContent? _stagedNext;
    private int _revisionCounter;

    public HotReloadContentStore(ImmutableWorldContent initial)
    {
        _current = initial ?? throw new ArgumentNullException(nameof(initial));
        _revisionCounter = initial.Revision;
    }

    public ImmutableWorldContent Current => Volatile.Read(ref _current);
    public bool HasStagedUpdate => Volatile.Read(ref _stagedNext) is not null;

    /// <summary>
    /// Valida e prepara um novo pacote .pak em background sem alterar o tick em execução.
    /// </summary>
    public ImmutableWorldContent StageBundleBytes(ReadOnlySpan<byte> pakBytes)
    {
        var nextRev = Interlocked.Increment(ref _revisionCounter);
        var loaded = ContentBundleCompiler.LoadFromBundleBytes(pakBytes, nextRev);
        Interlocked.Exchange(ref _stagedNext, loaded);
        return loaded;
    }

    /// <summary>
    /// Chamado exclusivamente pelo loop autoritativo entre o fim do Tick T e o início do Tick T+1.
    /// </summary>
    public bool TryCommitStagedAtTickBoundary(out ImmutableWorldContent? activated)
    {
        var candidate = Interlocked.Exchange(ref _stagedNext, null);
        if (candidate is null)
        {
            activated = null;
            return false;
        }

        if (string.Equals(candidate.ContentHash, _current.ContentHash, StringComparison.Ordinal))
        {
            activated = null;
            return false;
        }

        Interlocked.Exchange(ref _current, candidate);
        activated = candidate;
        return true;
    }
}
