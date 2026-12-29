using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation.WorldGen;

public enum WorldGenLayerId : byte
{
    ReliefAndElevation = 1,
    Hydrology = 2,
    ClimateAndBiomes = 3,
    CitiesLandmarksAndHarbors = 4,
    RoadsAndBridges = 5,
    LoopableHunts = 6,
    DungeonsVillagesAndRuins = 7,
    AutotilingAndCausalDecoration = 8,
    PopulationNpcsAndEvents = 9
}

public sealed record WorldRect2D(int MinX, int MinY, int MaxX, int MaxY)
{
    public bool Contains(int x, int y) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
}

public sealed record BakedCitySpec(
    string CityId,
    string Name,
    BiomeKind Biome,
    RegionEmotionKind Emotion,
    TileCoord TempleSpawn,
    TileCoord DepotTile,
    WorldRect2D Bounds,
    bool HasSewerSubfloor,
    TileCoord? HarborDockTile,
    IReadOnlyList<(string NpcId, string RoleTag, TileCoord Position)> Npcs,
    int LogicalDifficultyTier); // Apenas lógico/interno, JAMAIS exibido ao jogador!

public sealed record BakedRegionalLandmark(
    string LandmarkId,
    string Title,
    BiomeKind Biome,
    TileCoord Center,
    string VisualDescription);

public sealed record BakedHarborBoatRoute(
    string RouteId,
    string FromCityId,
    TileCoord FromBoatTile,
    string ToCityId,
    TileCoord ToArrivalTile,
    int FareGold);

public sealed record BakedUnlockableShortcut(
    string ShortcutId,
    string Title,
    TileCoord LeverTile,
    TileCoord GateOrBridgeTile,
    TerrainTileKind UnlockedTerrain);

public sealed record BakedMonsterSpawnPoint(
    string SpawnId,
    string MonsterTemplateId,
    TileCoord Position,
    int RespawnTicks,
    bool IsRiskVariantPack = false,
    string? OwningHuntId = null);

public sealed record BakedLoopableHuntSpec(
    string HuntId,
    string Title,
    BiomeKind Biome,
    int TargetLevel,
    HuntRewardFocusKind Focus,
    TileCoord EntranceTile,
    TileCoord SafeRestPocketTile,
    IReadOnlyList<TileCoord> MainLoopWaypoints,
    IReadOnlyList<TileCoord> RiskVariantWaypoints,
    IReadOnlyList<string> MonsterTemplateIds,
    double EstimatedLapSeconds,
    double ConfiguredRespawnSeconds,
    string RareHuntBossTemplateId,
    TileCoord RareBossAnchorTile);

public sealed record BakedDungeonSpec(
    string DungeonId,
    string Title,
    BiomeKind Biome,
    int RecommendedLevel,
    TileCoord SurfaceEntrance,
    int FloorCount,
    TileCoord? MiniBossTile,
    string? MiniBossTemplateId,
    TileCoord BossArenaCenter,
    string FinalBossTemplateId,
    TileCoord PostBossExitShortcutTile,
    TileCoord PostBossSurfaceReturnTile,
    IReadOnlyList<(string ChestId, TileCoord Tile, string RewardItemTemplateId)> ProtectedChests,
    IReadOnlyList<(string DoorId, TileCoord Tile, string RequiredKeyItemId)> KeyDoors,
    IReadOnlyList<TileCoord> SignalizedTrapTiles);

public sealed record BakedRuinOrVillageSpec(
    string SiteId,
    string Kind, // "Ruin" | "VillageSmall" | "VillageMedium" | "VillageLarge"
    string Title,
    string EnvironmentalStory,
    BiomeKind Biome,
    TileCoord Center,
    int TargetLevel);

public sealed record BakedSecretSpec(
    string SecretId,
    string Mechanism, // "ShovelMound" | "RopeSpot" | "HiddenLever"
    TileCoord TriggerTile,
    TileCoord DestinationOrUnlockedTile,
    string VisualClueDescription);

public sealed record BakedSimulatedNpcSpec(
    string NpcActorId,
    string DisplayName,
    SimulatedNpcArchetype Archetype,
    SimulatedNpcPersonality Personality,
    ushort OutfitId,
    int Level,
    IReadOnlyList<TileCoord> PatrolWaypoints,
    IReadOnlyList<string> EquippedItemTemplateIds,
    IReadOnlyList<string> ShortBarkKeys);

/// <summary>
/// Documento completo do mundo fixo salvo em disco (data/world/baked_world_v2.slopiamap):
/// - Contém os metadados semânticos em JSON + os chunks 32×32 dos 13 andares (Z = -6..+6) comprimidos com Brotli;
/// - Preserva regiões editadas ou travadas à mão (HandLocked);
/// - Carregado instantaneamente pelo Slopia.Server no boot (sem regenerar o mundo a cada início).
/// </summary>
public sealed class BakedWorldDocument
{
    private static readonly byte[] Magic = "SLMAP2"u8.ToArray();

    public ulong Seed { get; set; }
    public int HalfExtentSqm { get; set; } = 256;
    public TileCoord StarterTempleSpawn { get; set; } = new(0, 0, 0);
    public List<BakedCitySpec> Cities { get; set; } = [];
    public List<BakedRegionalLandmark> Landmarks { get; set; } = [];
    public List<BakedHarborBoatRoute> BoatRoutes { get; set; } = [];
    public List<BakedUnlockableShortcut> UnlockableShortcuts { get; set; } = [];
    public List<BakedLoopableHuntSpec> Hunts { get; set; } = [];
    public List<BakedDungeonSpec> Dungeons { get; set; } = [];
    public List<BakedRuinOrVillageSpec> RuinsAndVillages { get; set; } = [];
    public List<BakedSecretSpec> Secrets { get; set; } = [];
    public List<BakedMonsterSpawnPoint> Spawns { get; set; } = [];
    public List<BakedSimulatedNpcSpec> SimulatedNpcs { get; set; } = [];

    private static readonly JsonSerializerOptions MetaJsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public void SaveToFile(string filePath, WorldGrid3D grid)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        using var raw = new MemoryStream();
        using (var bw = new BinaryWriter(raw, Encoding.UTF8, leaveOpen: true))
        {
            var metaJson = JsonSerializer.SerializeToUtf8Bytes(this, MetaJsonOpts);
            bw.Write(metaJson.Length);
            bw.Write(metaJson);

            var cells = grid.EnumerateInitializedRichCells().ToList();
            bw.Write(cells.Count);
            foreach (var (_, coord, cell) in cells)
            {
                bw.Write((short)coord.X);
                bw.Write((short)coord.Y);
                bw.Write(coord.Z);
                bw.Write((byte)cell.Ground);
                bw.Write((byte)cell.Biome);
                bw.Write((byte)cell.Prop);
                bw.Write(cell.VariantAndLight);
                bw.Write((ushort)cell.SemanticFlags);
            }
        }

        using var fs = File.Create(filePath);
        fs.Write(Magic);
        using var brotli = new BrotliStream(fs, CompressionLevel.Fastest);
        raw.Position = 0;
        raw.CopyTo(brotli);
    }

    public static BakedWorldDocument LoadFromFile(string filePath, WorldGrid3D targetGrid)
    {
        using var fs = File.OpenRead(filePath);
        Span<byte> hdr = stackalloc byte[Magic.Length];
        if (fs.Read(hdr) != Magic.Length || !hdr.SequenceEqual(Magic))
            throw new InvalidDataException($"Cabeçalho inválido em '{filePath}' (esperado SLMAP2).");

        using var brotli = new BrotliStream(fs, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        brotli.CopyTo(raw);
        raw.Position = 0;

        using var br = new BinaryReader(raw, Encoding.UTF8);
        var metaLen = br.ReadInt32();
        var metaBytes = br.ReadBytes(metaLen);
        var doc = JsonSerializer.Deserialize<BakedWorldDocument>(metaBytes, MetaJsonOpts)
            ?? throw new InvalidDataException("Metadados nulos em SLMAP2.");
        targetGrid.WorldBoundaryHalfExtent = doc.HalfExtentSqm;

        var cellCount = br.ReadInt32();
        for (var i = 0; i < cellCount; i++)
        {
            var x = br.ReadInt16();
            var y = br.ReadInt16();
            var z = br.ReadSByte();
            var ground = (TerrainTileKind)br.ReadByte();
            var biome = (BiomeKind)br.ReadByte();
            var prop = (TilePropKind)br.ReadByte();
            var varLight = br.ReadByte();
            var semFlags = (TileSemanticFlags)br.ReadUInt16();
            targetGrid.SetRichCell(new TileCoord(x, y, z), new RichTileCell(ground, biome, prop, varLight, semFlags));
        }

        return doc;
    }
}
