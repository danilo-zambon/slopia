using System.Collections.Concurrent;
using Slopia.Core.Models;

namespace Slopia.Server.World;

public sealed record CityHubInfo(string Id, string Name, GridPos Spawn, int MinX, int MaxX, int MinY, int MaxY);

internal sealed class WorldChunk
{
    public const int Size = 32;
    public required int ChunkX { get; init; }
    public required int ChunkY { get; init; }
    public required int Z { get; init; }
    public TileType[,] Tiles { get; } = new TileType[Size, Size];
    public BiomeType[,] Biomes { get; } = new BiomeType[Size, Size];
}

/// <summary>
/// Gerador procedural INFINITO multi-andar (6 níveis verticais Z = -3..+2 estilo Minecraft × Tibia) baseado em chunks 32×32:
/// - Geografia continental realista: mares (DeepWater/Water), praias, lagos orgânicos, rios sinuosos e cadeias montanhosas contínuas
/// - 18 biomas extensos e bem divididos via clima (Temperatura × Umidade × Elevação) com Domain Warping e transições suaves nas bordas
/// - 3 Cidades grandes e coerentes, 10 Masmorras físicas, 4 Raides Endgame, Ruínas, Marcos Temáticos e Aldeias Inimigas
/// - Sistema infinito sob demanda de Hunts (Áreas de Farm 48×48 com 1–3 espécies específicas por área e andar Z)
///   e Grandes Dungeons (Z=0..-3) / Torres (Z=0..+2) espaçadas em macro-regiões 96×96 com estruturas menores entre elas!
/// </summary>
public sealed class ProceduralMapGenerator
{
    public const int ChunkSize = WorldChunk.Size;
    public const int MinZ = -3;
    public const int MaxZ = 2;

    public string ZoneName { get; } = "Mundo Infinito de Slopia";
    public int Width { get; }
    public int Height { get; }
    public int Seed { get; }
    public GridPos TownSpawn { get; }
    public GridPos CentralCitySpawn { get; }
    public GridPos EasternCitySpawn { get; }
    public GridPos PvpZoneSamplePos { get; }
    public IReadOnlyList<CityHubInfo> Cities => Structures.Cities;
    public WorldStructureRegistry Structures { get; }
    public WorldAccessibilityReport AccessibilityReport { get; }

    private readonly record struct RoadSegment(
        int StartX,
        int StartY,
        int EndX,
        int EndY,
        bool HorizontalPrimary,
        int HalfWidthNearStart,
        int HalfWidthBody,
        double MeanderAmp);

    private readonly ConcurrentDictionary<(int Cx, int Cy, int Z), WorldChunk> _chunks = new();
    private readonly ConcurrentDictionary<(int X, int Y, int Z), TileType> _dynamicTileOverrides = new();
    private long _tileRevision;
    public long TileRevision => Volatile.Read(ref _tileRevision);
    private readonly ConcurrentDictionary<(int X, int Y, int Z), GridPos3D> _dynamicStairLinks = new();
    private readonly Dictionary<(int X, int Y, int Z), TileType> _accessibilityTileOverrides = new();
    private readonly List<RoadSegment> _roadNetwork = [];

    public int GeneratedChunkCount => _chunks.Count;

    public ProceduralMapGenerator(int seed = 1337, int width = 180, int height = 104)
    {
        Seed = seed;
        Width = width;
        Height = height;

        Structures = new WorldStructureRegistry(seed, width, height);
        TownSpawn = Structures.Cities[0].Spawn;
        CentralCitySpawn = Structures.Cities[1].Spawn;
        EasternCitySpawn = Structures.Cities[2].Spawn;

        var midY = height / 2;
        PvpZoneSamplePos = new GridPos(EasternCitySpawn.X + 46, EasternCitySpawn.Y);

        // Constrói a rede de estradas ponto-a-ponto ligando TODOS os 12 portões das cidades a destinos reais (zero estradas acabando do nada!)
        BuildWorldRoadNetwork();

        // Garante que PvpZoneSamplePos tenha um pátio/marco real da Fronteira PvP onde a Estrada Real Leste termina!
        for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
                _dynamicTileOverrides[(PvpZoneSamplePos.X + dx, PvpZoneSamplePos.Y + dy, 0)] = TileType.PvpGround;
        _dynamicTileOverrides[(PvpZoneSamplePos.X + 2, PvpZoneSamplePos.Y - 2, 0)] = TileType.Monument;
        _dynamicTileOverrides[(PvpZoneSamplePos.X + 2, PvpZoneSamplePos.Y + 2, 0)] = TileType.Campfire;

        // ANTES da geração procedural de chunks: verifica acessibilidade de TODAS as estruturas do mapa
        // e esculpe passagens/pontes/trilhas mínimas para garantir que nenhuma estrutura fique inacessível!
        AccessibilityReport = WorldAccessibilityValidator.VerifyAndEnsureAllAccessible(
            Structures,
            TownSpawn,
            PvpZoneSamplePos,
            ComputeBaseSurfaceTileForValidation,
            ComputeBaseNonSurfaceTileForValidation,
            _accessibilityTileOverrides);

        // Pré-gera os chunks de superfície (Z=0) da área inicial para resposta instantânea
        var maxCx = FloorDiv(Width - 1, ChunkSize);
        var maxCy = FloorDiv(Height - 1, ChunkSize);
        for (var cy = 0; cy <= maxCy; cy++)
        {
            for (var cx = 0; cx <= maxCx; cx++)
            {
                GetOrCreateChunk(cx, cy, 0);
            }
        }
    }

    public TileType GetTile(int x, int y, int z = 0)
    {
        var cz = Math.Clamp(z, MinZ, MaxZ);
        if (_dynamicTileOverrides.TryGetValue((x, y, cz), out var dynTile))
            return dynTile;

        var cx = FloorDiv(x, ChunkSize);
        var cy = FloorDiv(y, ChunkSize);
        var chunk = GetOrCreateChunk(cx, cy, cz);
        return chunk.Tiles[FloorMod(x, ChunkSize), FloorMod(y, ChunkSize)];
    }

    public BiomeType GetBiome(int x, int y, int z = 0)
    {
        var cz = Math.Clamp(z, MinZ, MaxZ);
        var cx = FloorDiv(x, ChunkSize);
        var cy = FloorDiv(y, ChunkSize);
        var chunk = GetOrCreateChunk(cx, cy, cz);
        return chunk.Biomes[FloorMod(x, ChunkSize), FloorMod(y, ChunkSize)];
    }

    public bool IsWalkable(int x, int y, int z = 0) => TileGlyphs.IsWalkable(GetTile(x, y, z));

    public void SetDynamicTile(int x, int y, int z, TileType tile)
    {
        _dynamicTileOverrides[(x, y, Math.Clamp(z, MinZ, MaxZ))] = tile;
        Interlocked.Increment(ref _tileRevision);
    }

    public void ClearDynamicTile(int x, int y, int z)
    {
        if (_dynamicTileOverrides.TryRemove((x, y, Math.Clamp(z, MinZ, MaxZ)), out _))
            Interlocked.Increment(ref _tileRevision);
    }

    public void SetDynamicStairLink(int x, int y, int lowZ, int highZ, int landingDx = 0, int landingDy = 1)
    {
        SetDynamicTile(x, y, lowZ, TileType.StairsUp);
        SetDynamicTile(x, y, highZ, TileType.StairsDown);
        _dynamicStairLinks[(x, y, lowZ)] = new GridPos3D(x + landingDx, y + landingDy, highZ);
        _dynamicStairLinks[(x, y, highZ)] = new GridPos3D(x + landingDx, y + landingDy, lowZ);
    }

    public bool TryResolveStairDestination(int x, int y, int z, out GridPos3D destination)
    {
        if (_dynamicStairLinks.TryGetValue((x, y, z), out destination))
            return true;

        if (Structures.TryGetStairLink(x, y, z, out destination))
            return true;

        var tile = GetTile(x, y, z);
        if (tile == TileType.StairsUp && z < MaxZ)
        {
            var dest = FindNearestWalkableLanding(x, y, z + 1);
            if (dest.HasValue)
            {
                destination = dest.Value;
                return true;
            }
        }
        else if (tile == TileType.StairsDown && z > MinZ)
        {
            var dest = FindNearestWalkableLanding(x, y, z - 1);
            if (dest.HasValue)
            {
                destination = dest.Value;
                return true;
            }
        }

        destination = default;
        return false;
    }

    private GridPos3D? FindNearestWalkableLanding(int x, int y, int targetZ)
    {
        (int Dx, int Dy)[] offsets = [(0, 1), (1, 0), (0, -1), (-1, 0), (1, 1), (-1, 1), (1, -1), (-1, -1), (0, 0)];
        foreach (var (dx, dy) in offsets)
        {
            var nx = x + dx;
            var ny = y + dy;
            var t = GetTile(nx, ny, targetZ);
            if (TileGlyphs.IsWalkable(t) && t is not (TileType.StairsUp or TileType.StairsDown))
                return new GridPos3D(nx, ny, targetZ);
        }
        return null;
    }

    public ZoneType GetZoneType(int x, int y, int z = 0)
    {
        var biome = GetBiome(x, y, z);
        return biome switch
        {
            BiomeType.Town => ZoneType.SafeTown,
            BiomeType.PvpFrontier => ZoneType.OpenPvp,
            _ => ZoneType.WildPve
        };
    }

    public (int OriginX, int OriginY, string[] Rows) GetViewportTiles(int centerX, int centerY, int viewWidth = 52, int viewHeight = 40, int z = 0)
    {
        var (originX, originY, rows, _) = GetViewportTilesAndBiomes(centerX, centerY, viewWidth, viewHeight, z);
        return (originX, originY, rows);
    }

    public (int OriginX, int OriginY, string[] TileRows, string[] BiomeRows) GetViewportTilesAndBiomes(int centerX, int centerY, int viewWidth = 52, int viewHeight = 40, int z = 0)
    {
        var originX = centerX - (viewWidth / 2);
        var originY = centerY - (viewHeight / 2);
        var tileRows = new string[viewHeight];
        var biomeRows = new string[viewHeight];
        var tileBuf = new char[viewWidth];
        var biomeBuf = new char[viewWidth];

        for (var ry = 0; ry < viewHeight; ry++)
        {
            var wy = originY + ry;
            for (var rx = 0; rx < viewWidth; rx++)
            {
                var wx = originX + rx;
                tileBuf[rx] = TileGlyphs.ToChar(GetTile(wx, wy, z));
                biomeBuf[rx] = (char)('a' + (int)GetBiome(wx, wy, z));
            }
            tileRows[ry] = new string(tileBuf);
            biomeRows[ry] = new string(biomeBuf);
        }

        return (originX, originY, tileRows, biomeRows);
    }

    public int GetDungeonBracketForPortal(int x, int y)
    {
        var dist = Math.Sqrt(Math.Pow(x - TownSpawn.X, 2) + Math.Pow(y - TownSpawn.Y, 2));
        var levelEst = Math.Clamp((int)(dist * 0.42), 1, 95);
        return Math.Clamp(((levelEst - 1) / 10) * 10 + 1, 1, 91);
    }

    public HuntZoneInfo? GetHuntZoneAt(int x, int y, int z = 0)
    {
        var cz = Math.Clamp(z, MinZ, MaxZ);
        var biome = GetBiome(x, y, cz);
        if (biome == BiomeType.Town && cz >= 0)
            return null;

        return WorldHuntRegistry.ResolveHuntAt(x, y, cz, biome, Seed);
    }

    public string GetRegionNameAt(int x, int y, int z = 0)
    {
        var cz = Math.Clamp(z, MinZ, MaxZ);
        var structure = Structures.FindStructureAt(x, y, cz);
        if (structure is not null)
        {
            return cz == 0 ? structure.Name : $"{structure.Name} ({TileGlyphs.FormatFloorLabel(cz)})";
        }

        foreach (var c in Cities)
        {
            if (x >= c.MinX && x <= c.MaxX && y >= c.MinY && y <= c.MaxY)
                return cz == 0 ? c.Name : $"{c.Name} ({TileGlyphs.FormatFloorLabel(cz)})";
        }

        var biome = GetBiome(x, y, cz);
        var biomeLabel = GetBiomeLabelPtBr(biome);
        var hunt = GetHuntZoneAt(x, y, cz);
        if (hunt is not null)
        {
            return cz == 0
                ? $"{biomeLabel} - {hunt.Name}"
                : $"{hunt.Name} ({TileGlyphs.FormatFloorLabel(cz)})";
        }

        return cz == 0 ? biomeLabel : $"{biomeLabel} ({TileGlyphs.FormatFloorLabel(cz)})";
    }

    public (int MinLevel, int MaxLevel) GetRecommendedLevelRange(int x, int y, BiomeType biome, int z = 0)
    {
        var structure = Structures.FindStructureAt(x, y, z);
        if (structure is { Kind: StructureKind.Dungeon or StructureKind.Raid or StructureKind.EnemyVillage })
        {
            var minL = Math.Clamp(structure.RecommendedLevel, 1, 96);
            var maxL = Math.Clamp(minL + 9, minL + 2, 100);
            return (minL, maxL);
        }

        // Progressão realista por distância a partir do Spawn (Vila de Slopia):
        // Perto do spawn = criaturas fracas (Nv. 1-2) para iniciantes conseguirem matar com facilidade;
        // Quanto mais longe do spawn, progressivamente mais fortes até o endgame Nv. 100!
        var dist = Math.Sqrt(Math.Pow(x - TownSpawn.X, 2) + Math.Pow(y - TownSpawn.Y, 2));

        // Cinturão iniciante seguro e suave ao redor do spawn (dist <= 34)
        if (dist <= 34.0 && z == 0)
            return (1, 2);

        if (dist <= 56.0 && z == 0)
            return (2, 5);

        var (distMin, distMax) = dist switch
        {
            <= 90.0 => (5, 12),
            <= 135.0 => (12, 24),
            <= 185.0 => (24, 42),
            <= 235.0 => (42, 64),
            <= 310.0 => (62, 84),
            _ => (80, 100)
        };

        var biomeBonus = biome switch
        {
            BiomeType.Volcano or BiomeType.Ashlands => 4,
            BiomeType.ArcaneRuins => 6,
            BiomeType.CorruptedAbyss or BiomeType.PvpFrontier => 8,
            _ => 0
        };

        var depthBonus = z < 0 ? Math.Abs(z) * 3 : (z > 0 ? z * 2 : 0);
        var minLv = Math.Clamp(distMin + biomeBonus + depthBonus, 1, 96);
        var maxLv = Math.Clamp(Math.Max(distMax + biomeBonus + depthBonus, minLv + 4), minLv + 2, 100);
        return (minLv, maxLv);
    }

    public GridPos FindRandomWalkableInWildPve(Random rng)
    {
        for (var tries = 0; tries < 350; tries++)
        {
            var x = rng.Next(-60, Width + 90);
            var y = rng.Next(-60, Height + 60);
            if (IsWalkable(x, y, 0) && GetZoneType(x, y, 0) == ZoneType.WildPve &&
                GetTile(x, y, 0) is not (TileType.StairsUp or TileType.StairsDown or TileType.TrapTile))
                return new GridPos(x, y);
        }

        return new GridPos(TownSpawn.X + 18, TownSpawn.Y);
    }

    public GridPos FindRandomWalkableInBiome(BiomeType targetBiome, Random rng)
    {
        for (var tries = 0; tries < 700; tries++)
        {
            var x = rng.Next(-260, Width + 280);
            var y = rng.Next(-260, Height + 260);
            if (GetBiome(x, y, 0) == targetBiome && IsWalkable(x, y, 0) &&
                GetTile(x, y, 0) is not (TileType.StairsUp or TileType.StairsDown or TileType.TrapTile))
                return new GridPos(x, y);
        }

        return FindRandomWalkableInWildPve(rng);
    }

    public GridPos? FindRandomWalkableNear(int centerX, int centerY, int minDist, int maxDist, Random rng, int z = 0)
    {
        for (var tries = 0; tries < 75; tries++)
        {
            var angle = rng.NextDouble() * Math.PI * 2.0;
            var dist = minDist + rng.NextDouble() * Math.Max(1, maxDist - minDist);
            var wx = centerX + (int)Math.Round(Math.Cos(angle) * dist);
            var wy = centerY + (int)Math.Round(Math.Sin(angle) * dist);
            var tile = GetTile(wx, wy, z);
            if (TileGlyphs.IsWalkable(tile) &&
                GetZoneType(wx, wy, z) != ZoneType.SafeTown &&
                tile is not (TileType.StairsUp or TileType.StairsDown or TileType.TrapTile))
                return new GridPos(wx, wy);
        }

        return null;
    }

    public string[] ToTileRows(int z = 0)
    {
        var rows = new string[Height];
        for (var y = 0; y < Height; y++)
        {
            var chars = new char[Width];
            for (var x = 0; x < Width; x++)
            {
                chars[x] = TileGlyphs.ToChar(GetTile(x, y, z));
            }
            rows[y] = new string(chars);
        }

        return rows;
    }

    private WorldChunk GetOrCreateChunk(int cx, int cy, int z) =>
        _chunks.GetOrAdd((cx, cy, z), static (key, self) => self.GenerateChunk(key.Cx, key.Cy, key.Z), this);

    private WorldChunk GenerateChunk(int cx, int cy, int z)
    {
        var chunk = new WorldChunk { ChunkX = cx, ChunkY = cy, Z = z };
        var startX = cx * ChunkSize;
        var startY = cy * ChunkSize;

        if (z == 0)
            GenerateSurfaceChunk(chunk, cx, cy, startX, startY);
        else if (z > 0)
            GenerateUpperElevationChunk(chunk, cx, cy, z, startX, startY);
        else
            GenerateUndergroundChunk(chunk, cx, cy, z, startX, startY);

        // Estruturas procedurais infinitas sob demanda (Macro 96×96: Dungeons Z=0..-3 e Torres Z=0..+2 | Micro 48×48: acampamentos, tocas e santuários!)
        StampProceduralWorldFeatures(chunk, z, startX, startY);

        // Sobrepõe as estruturas fixas elaboradas (Cidades, 10 Masmorras, 4 Raides, Ruínas, Homenagens Anime/Jogos, Estalagens, Minas)
        for (var ly = 0; ly < ChunkSize; ly++)
        {
            var wy = startY + ly;
            for (var lx = 0; lx < ChunkSize; lx++)
            {
                var wx = startX + lx;
                if (Structures.TryGetBiomeOverride(wx, wy, z, out var ovBiome))
                    chunk.Biomes[lx, ly] = ovBiome;
                if (Structures.TryGetStaticTile(wx, wy, z, out var ovTile))
                    chunk.Tiles[lx, ly] = ovTile;
            }
        }

        // Aplica correções de acessibilidade pré-computadas (pontes estreitas, desfiladeiros, trilhas e portas)
        if (_accessibilityTileOverrides.Count > 0)
        {
            for (var ly = 0; ly < ChunkSize; ly++)
            {
                var wy = startY + ly;
                for (var lx = 0; lx < ChunkSize; lx++)
                {
                    if (_accessibilityTileOverrides.TryGetValue((startX + lx, wy, z), out var carvedTile))
                        chunk.Tiles[lx, ly] = carvedTile;
                }
            }
        }

        // Garante que NENHUMA porta (Door) neste chunk abra para parede, água/mar ou obstáculo bloqueante!
        SanitizeChunkDoors(chunk, z, startX, startY);

        return chunk;
    }

    private TileType ComputeBaseSurfaceTileForValidation(int wx, int wy)
    {
        if (_dynamicTileOverrides.TryGetValue((wx, wy, 0), out var dyn))
            return dyn;

        if (Structures.TryGetStaticTile(wx, wy, 0, out var staticTile))
            return staticTile;

        var biome = ComputeBiomeAt(wx, wy);
        var tile = ComputeSurfaceTerrainTile(wx, wy, biome);
        if (biome != BiomeType.Town && IsOnOrganicHighway(wx, wy))
        {
            tile = tile is TileType.Water or TileType.DeepWater or TileType.Lava
                ? TileType.Bridge
                : TileType.Road;
        }
        return tile;
    }

    private TileType ComputeBaseNonSurfaceTileForValidation(int wx, int wy, int z)
    {
        if (_dynamicTileOverrides.TryGetValue((wx, wy, z), out var dyn))
            return dyn;

        if (Structures.TryGetStaticTile(wx, wy, z, out var staticTile))
            return staticTile;

        var surfaceBiome = ComputeBiomeAt(wx, wy);
        if (z > 0)
        {
            var ridge = SampleMountainRidge(wx, wy);
            var cont = SampleContinentalElevation(wx, wy);
            if (z == 1 && ridge > 0.78 && cont > 0.42 && surfaceBiome != BiomeType.Town)
            {
                if (ridge < 0.815) return TileType.Cliff;
                return surfaceBiome is BiomeType.Tundra or BiomeType.FrozenPeaks
                    ? TileType.Snow
                    : (surfaceBiome is BiomeType.Volcano or BiomeType.Ashlands ? TileType.AshGround : TileType.CaveFloor);
            }
            if (z == 2 && ridge > 0.88 && cont > 0.50 && surfaceBiome != BiomeType.Town)
                return ridge < 0.905 ? TileType.Cliff : TileType.Snow;
            return TileType.VoidAir;
        }

        var caveNoise = FbmNoise3(wx + (z * 97), wy - (z * 53), scale: 26.0, Seed ^ 0x51F2A3);
        var threshold = z == -1 ? 0.65 : (z == -2 ? 0.70 : 0.73);
        if (caveNoise > threshold)
        {
            var detail = HashNoise(wx * 5 + z, wy * 7 - z, Seed ^ 0x9999);
            if (z <= -2 && detail > (z == -3 ? 0.90 : 0.93))
                return surfaceBiome is BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss ? TileType.Lava : TileType.Crystal;
            return TileType.CaveFloor;
        }
        return TileType.CaveWall;
    }

    private void GenerateSurfaceChunk(WorldChunk chunk, int cx, int cy, int startX, int startY)
    {
        for (var ly = 0; ly < ChunkSize; ly++)
        {
            var wy = startY + ly;
            for (var lx = 0; lx < ChunkSize; lx++)
            {
                var wx = startX + lx;
                var biome = ComputeBiomeAt(wx, wy);
                chunk.Biomes[lx, ly] = biome;
                chunk.Tiles[lx, ly] = ComputeSurfaceTerrainTile(wx, wy, biome);
            }
        }

        // Limpa qualquer tile isolado 1×1 de Água ou Lava solto em terra firme (garante fronteiras de mar/rios/lagos nítidas e contínuas!)
        SanitizeSurfaceWaterAndLavaSpecks(chunk, startX, startY);

        // Estradas orgânicas sinuosas ligando as 3 Cidades Seguras e cortando rios com Pontes!
        for (var ly = 0; ly < ChunkSize; ly++)
        {
            var wy = startY + ly;
            for (var lx = 0; lx < ChunkSize; lx++)
            {
                var wx = startX + lx;
                if (chunk.Biomes[lx, ly] == BiomeType.Town)
                    continue;

                if (IsOnOrganicHighway(wx, wy))
                {
                    var cur = chunk.Tiles[lx, ly];
                    chunk.Tiles[lx, ly] = cur is TileType.Water or TileType.DeepWater or TileType.Lava
                        ? TileType.Bridge
                        : TileType.Road;
                }
            }
        }

        // Entradas naturais de cadeias montanhosas (escada '<' subindo para platô Z = +1)
        if (FloorMod(cx, 3) == 1 && FloorMod(cy, 3) == 1)
        {
            var mx = startX + 16;
            var my = startY + 16;
            if (chunk.Biomes[16, 16] != BiomeType.Town &&
                IsMountainRangeAt(mx, my) &&
                !Structures.TryGetStaticTile(mx, my, 0, out _))
            {
                chunk.Tiles[16, 16] = TileType.StairsUp;
                chunk.Tiles[16, 17] = TileType.Road;
                chunk.Tiles[15, 16] = TileType.Road;
            }
        }
    }

    private void GenerateUpperElevationChunk(WorldChunk chunk, int cx, int cy, int z, int startX, int startY)
    {
        for (var ly = 0; ly < ChunkSize; ly++)
        {
            var wy = startY + ly;
            for (var lx = 0; lx < ChunkSize; lx++)
            {
                var wx = startX + lx;
                var surfaceBiome = ComputeBiomeAt(wx, wy);
                chunk.Biomes[lx, ly] = surfaceBiome;

                // Platôs elevados naturais sobre as Cadeias Montanhosas (Z = +1 caminhável, Z = +2 cumes altíssimos!)
                var ridge = SampleMountainRidge(wx, wy);
                var cont = SampleContinentalElevation(wx, wy);
                if (z == 1 && ridge > 0.78 && cont > 0.42 && surfaceBiome != BiomeType.Town)
                {
                    var isEdge = ridge < 0.815;
                    if (isEdge)
                        chunk.Tiles[lx, ly] = TileType.Cliff;
                    else
                        chunk.Tiles[lx, ly] = surfaceBiome is BiomeType.Tundra or BiomeType.FrozenPeaks
                            ? TileType.Snow
                            : (surfaceBiome is BiomeType.Volcano or BiomeType.Ashlands ? TileType.AshGround : TileType.CaveFloor);
                }
                else if (z == 2 && ridge > 0.88 && cont > 0.50 && surfaceBiome != BiomeType.Town)
                {
                    chunk.Tiles[lx, ly] = ridge < 0.905 ? TileType.Cliff : TileType.Snow;
                }
                else
                {
                    chunk.Tiles[lx, ly] = TileType.VoidAir;
                }
            }
        }

        // Conecta o platô natural da montanha em Z=+1 à escada de subida em Z=0
        if (z == 1 && FloorMod(cx, 3) == 1 && FloorMod(cy, 3) == 1)
        {
            var mx = startX + 16;
            var my = startY + 16;
            if (IsMountainRangeAt(mx, my) && chunk.Biomes[16, 16] != BiomeType.Town &&
                !Structures.TryGetStaticTile(mx, my, 1, out _))
            {
                for (var dy = -2; dy <= 2; dy++)
                    for (var dx = -2; dx <= 2; dx++)
                        chunk.Tiles[16 + dx, 16 + dy] = TileType.CaveFloor;
                chunk.Tiles[16, 16] = TileType.StairsDown;
            }
        }
    }

    private void GenerateUndergroundChunk(WorldChunk chunk, int cx, int cy, int z, int startX, int startY)
    {
        for (var ly = 0; ly < ChunkSize; ly++)
        {
            var wy = startY + ly;
            for (var lx = 0; lx < ChunkSize; lx++)
            {
                var wx = startX + lx;
                var surfaceBiome = ComputeBiomeAt(wx, wy);
                // Cavernas de Cristal existem naturalmente no subsolo (Z=-1..-3) sob regiões frias/montanhosas/arcanas!
                var underBiome = surfaceBiome switch
                {
                    BiomeType.Town => BiomeType.Town,
                    BiomeType.FrozenPeaks or BiomeType.ArcaneRuins => BiomeType.CrystalCavern,
                    _ => surfaceBiome
                };
                chunk.Biomes[lx, ly] = underBiome;

                // Cavernas orgânicas naturais nos 3 andares de subsolo (Z=-1, -2, -3) usando FBM de caverna!
                var caveNoise = FbmNoise3(wx + (z * 97), wy - (z * 53), scale: 26.0, Seed ^ 0x51F2A3);
                var threshold = z == -1 ? 0.65 : (z == -2 ? 0.70 : 0.73);
                if (caveNoise > threshold)
                {
                    var detail = HashNoise(wx * 5 + z, wy * 7 - z, Seed ^ 0x9999);
                    if (z <= -2 && detail > (z == -3 ? 0.90 : 0.93))
                        chunk.Tiles[lx, ly] = surfaceBiome is BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss ? TileType.Lava : TileType.Crystal;
                    else
                        chunk.Tiles[lx, ly] = TileType.CaveFloor;
                }
                else
                {
                    chunk.Tiles[lx, ly] = TileType.CaveWall;
                }
            }
        }
    }

    private bool IsProceduralFeatureBlockedAt(int ax, int ay, int radius)
    {
        // Nunca sobrepõe nenhuma cidade (com folga para arredores dos portões e estradas iniciais!)
        foreach (var city in Cities)
        {
            if (ax >= city.MinX - radius - 10 && ax <= city.MaxX + radius + 10 &&
                ay >= city.MinY - radius - 10 && ay <= city.MaxY + radius + 10)
                return true;
        }

        // Nunca sobrepõe a área central de proteção do PvP Sample
        if (Math.Abs(ax - PvpZoneSamplePos.X) <= radius + 6 && Math.Abs(ay - PvpZoneSamplePos.Y) <= radius + 6)
            return true;

        // Nunca sobrepõe nenhuma estrutura fixa catalogada
        foreach (var s in Structures.Structures)
        {
            if (Math.Abs(ax - s.CenterX) <= s.RadiusX + radius + 6 &&
                Math.Abs(ay - s.CenterY) <= s.RadiusY + radius + 6)
                return true;
        }

        // Evita bloquear diretamente a Estrada Real principal e impede estruturas sobre mar, rios, lagos ou penhascos!
        var centerCont = SampleContinentalElevation(ax, ay);
        if (centerCont < 0.29)
            return true;

        for (var dy = -radius; dy <= radius; dy += 2)
        {
            for (var dx = -radius; dx <= radius; dx += 2)
            {
                var wx = ax + dx;
                var wy = ay + dy;
                if (IsOnOrganicHighway(wx, wy))
                    return true;
                if (SampleContinentalElevation(wx, wy) < 0.275)
                    return true;
                var baseTile = ComputeSurfaceTerrainTile(wx, wy, ComputeBiomeAt(wx, wy));
                if (baseTile is TileType.Water or TileType.DeepWater or TileType.Lava or TileType.Cliff)
                    return true;
            }
        }

        // Garante que a saída sul da porta (ay + 5..ay + 8) também esteja em terra firme (nunca abrindo para o mar!)
        for (var dy = 5; dy <= 8; dy++)
        {
            var exitTile = ComputeSurfaceTerrainTile(ax, ay + dy, ComputeBiomeAt(ax, ay + dy));
            if (exitTile is TileType.Water or TileType.DeepWater or TileType.Lava or TileType.Cliff)
                return true;
        }

        return false;
    }

    private void StampProceduralWorldFeatures(WorldChunk chunk, int z, int startX, int startY)
    {
        var endX = startX + ChunkSize - 1;
        var endY = startY + ChunkSize - 1;

        void TrySet(int wx, int wy, TileType tile)
        {
            if (wx < startX || wx > endX || wy < startY || wy > endY)
                return;
            chunk.Tiles[wx - startX, wy - startY] = tile;
        }

        void TryFillRect(int x0, int y0, int x1, int y1, TileType tile)
        {
            var ix0 = Math.Max(x0, startX);
            var iy0 = Math.Max(y0, startY);
            var ix1 = Math.Min(x1, endX);
            var iy1 = Math.Min(y1, endY);
            for (var wy = iy0; wy <= iy1; wy++)
                for (var wx = ix0; wx <= ix1; wx++)
                    chunk.Tiles[wx - startX, wy - startY] = tile;
        }

        void TryHollowRect(int x0, int y0, int x1, int y1, TileType wall, TileType floor)
        {
            var ix0 = Math.Max(x0, startX);
            var iy0 = Math.Max(y0, startY);
            var ix1 = Math.Min(x1, endX);
            var iy1 = Math.Min(y1, endY);
            for (var wy = iy0; wy <= iy1; wy++)
            {
                for (var wx = ix0; wx <= ix1; wx++)
                {
                    var isBorder = wx == x0 || wx == x1 || wy == y0 || wy == y1;
                    chunk.Tiles[wx - startX, wy - startY] = isBorder ? wall : floor;
                }
            }
        }

        // 1. MACRO-POIs ESPAÇADOS (96×96 tiles): Grandes Dungeons 4-andares (Z=0..-3), Torres (Z=0..+2) e Fortes (Z=0..-1)
        var minMacroX = FloorDiv(startX - 14, WorldHuntRegistry.MacroCellSize);
        var maxMacroX = FloorDiv(endX + 14, WorldHuntRegistry.MacroCellSize);
        var minMacroY = FloorDiv(startY - 14, WorldHuntRegistry.MacroCellSize);
        var maxMacroY = FloorDiv(endY + 14, WorldHuntRegistry.MacroCellSize);

        for (var my = minMacroY; my <= maxMacroY; my++)
        {
            for (var mx = minMacroX; mx <= maxMacroX; mx++)
            {
                var (kind, ax, ay) = WorldHuntRegistry.EvaluateMacroPoi(mx, my, Seed);
                if (kind == MacroPoiKind.None)
                    continue;
                if (ax + 12 < startX || ax - 12 > endX || ay + 12 < startY || ay - 12 > endY)
                    continue;
                if (IsProceduralFeatureBlockedAt(ax, ay, radius: 11))
                    continue;

                var surfaceBiome = ComputeBiomeAt(ax, ay);
                if (surfaceBiome == BiomeType.Town)
                    continue;
                var naturalGround = GetDefaultDryFloorForBiome(surfaceBiome);

                if (kind == MacroPoiKind.DeepDungeon)
                {
                    // Grande Masmorra Procedural de 4 níveis verticais: Z=0 (Entrada) -> Z=-1 -> Z=-2 -> Z=-3 (Câmara Profunda!)
                    if (z == 0)
                    {
                        TryHollowRect(ax - 5, ay - 5, ax + 5, ay + 5, TileType.StoneWall, TileType.RuinsFloor);
                        TrySet(ax, ay + 5, TileType.Door);
                        TrySet(ax, ay + 6, naturalGround);
                        TrySet(ax, ay + 7, naturalGround);
                        TrySet(ax - 3, ay - 3, TileType.Monument);
                        TrySet(ax + 3, ay - 3, TileType.Campfire);
                        TrySet(ax, ay - 1, TileType.StairsDown);
                    }
                    else if (z == -1)
                    {
                        TryHollowRect(ax - 8, ay - 7, ax + 8, ay + 7, TileType.CaveWall, TileType.DungeonFloor);
                        TrySet(ax - 4, ay - 3, TileType.StoneWall);
                        TrySet(ax + 4, ay - 3, TileType.StoneWall);
                        TrySet(ax - 4, ay + 3, TileType.StoneWall);
                        TrySet(ax + 4, ay + 3, TileType.StoneWall);
                        TrySet(ax, ay - 1, TileType.StairsUp);
                        TrySet(ax - 6, ay, TileType.TrapTile);
                        TrySet(ax + 6, ay, TileType.TrapTile);
                        TrySet(ax, ay + 5, TileType.StairsDown);
                    }
                    else if (z == -2)
                    {
                        TryHollowRect(ax - 9, ay - 8, ax + 9, ay + 8, TileType.CaveWall, TileType.CaveFloor);
                        TryFillRect(ax - 7, ay - 2, ax + 7, ay + 2, TileType.DungeonFloor);
                        TrySet(ax, ay + 5, TileType.StairsUp);
                        TrySet(ax - 7, ay - 5, TileType.TreasureChest);
                        TrySet(ax + 5, ay - 4, TileType.TrapTile);
                        TrySet(ax - 5, ay + 4, TileType.TrapTile);
                        TrySet(ax, ay - 6, TileType.StairsDown);
                    }
                    else if (z == -3)
                    {
                        // 3º Subsolo Profundo (Câmara do Tesouro & Elite da Hunt!)
                        var hazard = surfaceBiome is BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss
                            ? TileType.Lava
                            : TileType.Crystal;
                        TryHollowRect(ax - 8, ay - 7, ax + 8, ay + 7, TileType.CaveWall, TileType.DungeonFloor);
                        TrySet(ax - 5, ay - 4, hazard);
                        TrySet(ax + 5, ay - 4, hazard);
                        TrySet(ax - 5, ay + 4, hazard);
                        TrySet(ax + 5, ay + 4, hazard);
                        TrySet(ax, ay - 6, TileType.StairsUp);
                        TrySet(ax, ay, TileType.Altar);
                        TrySet(ax, ay + 4, TileType.TreasureChest);
                    }
                }
                else if (kind == MacroPoiKind.WatchTower)
                {
                    // Grande Torre/Fortaleza Elevada de 3 níveis: Z=0 -> Z=+1 -> Z=+2!
                    if (z == 0)
                    {
                        TryHollowRect(ax - 5, ay - 5, ax + 5, ay + 5, TileType.StoneWall, TileType.RuinsFloor);
                        TrySet(ax, ay + 5, TileType.Door);
                        TrySet(ax, ay + 6, naturalGround);
                        TrySet(ax - 3, ay + 2, TileType.Campfire);
                        TrySet(ax + 3, ay - 3, TileType.StairsUp);
                    }
                    else if (z == 1)
                    {
                        TryHollowRect(ax - 5, ay - 5, ax + 5, ay + 5, TileType.StoneWall, TileType.HouseFloor);
                        TrySet(ax + 3, ay - 3, TileType.StairsDown);
                        TrySet(ax - 3, ay + 3, TileType.StairsUp);
                    }
                    else if (z == 2)
                    {
                        TryHollowRect(ax - 4, ay - 4, ax + 4, ay + 4, TileType.StoneWall, TileType.RuinsFloor);
                        TrySet(ax - 3, ay + 3, TileType.StairsDown);
                        TrySet(ax, ay - 2, TileType.TreasureChest);
                        TrySet(ax, ay, TileType.Monument);
                    }
                }
                else if (kind == MacroPoiKind.FortifiedCamp)
                {
                    // Forte / Acampamento Fortificado (Z=0 sobre solo natural + Cripta Z=-1)
                    if (z == 0)
                    {
                        TryHollowRect(ax - 5, ay - 5, ax + 5, ay + 5, TileType.Palisade, naturalGround);
                        TrySet(ax, ay + 5, naturalGround);
                        TrySet(ax, ay + 6, naturalGround);
                        TrySet(ax - 3, ay - 3, TileType.EnemyBanner);
                        TrySet(ax + 3, ay - 3, TileType.EnemyBanner);
                        TrySet(ax, ay, TileType.Campfire);
                        TrySet(ax + 2, ay + 2, TileType.StairsDown);
                    }
                    else if (z == -1)
                    {
                        TryHollowRect(ax - 6, ay - 5, ax + 6, ay + 5, TileType.CaveWall, TileType.DungeonFloor);
                        TrySet(ax + 2, ay + 2, TileType.StairsUp);
                        TrySet(ax - 3, ay - 2, TileType.TreasureChest);
                    }
                }
            }
        }

        // 2. MICRO-POIs INTERMEDIÁRIOS (48×48 tiles): estruturas menores e tocas entre as grandes dungeons!
        var minCellX = FloorDiv(startX - 8, WorldHuntRegistry.HuntCellSize);
        var maxCellX = FloorDiv(endX + 8, WorldHuntRegistry.HuntCellSize);
        var minCellY = FloorDiv(startY - 8, WorldHuntRegistry.HuntCellSize);
        var maxCellY = FloorDiv(endY + 8, WorldHuntRegistry.HuntCellSize);

        for (var cy = minCellY; cy <= maxCellY; cy++)
        {
            for (var cx = minCellX; cx <= maxCellX; cx++)
            {
                var (mkind, ax, ay) = WorldHuntRegistry.EvaluateMicroPoi(cx, cy, Seed);
                if (mkind == MicroPoiKind.None)
                    continue;
                if (ax + 8 < startX || ax - 8 > endX || ay + 8 < startY || ay - 8 > endY)
                    continue;

                // Evita sobrepor Macro-POI próximo
                var (macKind, macX, macY) = WorldHuntRegistry.EvaluateMacroPoi(
                    FloorDiv(ax, WorldHuntRegistry.MacroCellSize),
                    FloorDiv(ay, WorldHuntRegistry.MacroCellSize),
                    Seed);
                if (macKind != MacroPoiKind.None && Math.Abs(ax - macX) <= 22 && Math.Abs(ay - macY) <= 22)
                    continue;

                if (IsProceduralFeatureBlockedAt(ax, ay, radius: 7))
                    continue;

                var surfaceBiome = ComputeBiomeAt(ax, ay);
                if (surfaceBiome == BiomeType.Town)
                    continue;
                var microGround = GetDefaultDryFloorForBiome(surfaceBiome);

                switch (mkind)
                {
                    case MicroPoiKind.ShallowDen:
                        if (z == 0)
                        {
                            // Entrada natural de toca na superfície (sem chão cinza de caverna deslocado!)
                            TryFillRect(ax - 2, ay - 2, ax + 2, ay + 2, microGround);
                            TrySet(ax - 1, ay - 1, TileType.StoneWall);
                            TrySet(ax + 1, ay - 1, TileType.StoneWall);
                            TrySet(ax, ay, TileType.StairsDown);
                        }
                        else if (z == -1)
                        {
                            TryHollowRect(ax - 6, ay - 5, ax + 6, ay + 5, TileType.CaveWall, TileType.CaveFloor);
                            TrySet(ax, ay, TileType.StairsUp);
                            TrySet(ax - 3, ay - 2, TileType.TreasureChest);
                        }
                        break;

                    case MicroPoiKind.HunterCamp when z == 0:
                        // Acampamento de caçadores integrado ao solo natural do bioma (sem estrada solta!)
                        TryFillRect(ax - 2, ay - 2, ax + 2, ay + 2, microGround);
                        TrySet(ax - 2, ay - 2, TileType.Palisade);
                        TrySet(ax + 2, ay - 2, TileType.Palisade);
                        TrySet(ax, ay, TileType.Campfire);
                        TrySet(ax + 2, ay + 1, TileType.TreasureChest);
                        break;

                    case MicroPoiKind.RoadsideShrine when z == 0:
                        TryFillRect(ax - 2, ay - 2, ax + 2, ay + 2, microGround);
                        TrySet(ax - 2, ay - 2, TileType.StoneWall);
                        TrySet(ax + 2, ay - 2, TileType.StoneWall);
                        TrySet(ax - 2, ay + 2, TileType.StoneWall);
                        TrySet(ax + 2, ay + 2, TileType.StoneWall);
                        TrySet(ax, ay, TileType.Altar);
                        break;

                    case MicroPoiKind.AncientRuin when z == 0:
                        TryFillRect(ax - 3, ay - 2, ax + 3, ay + 2, TileType.RuinsFloor);
                        TrySet(ax - 3, ay - 2, TileType.StoneWall);
                        TrySet(ax - 3, ay - 1, TileType.StoneWall);
                        TrySet(ax + 3, ay - 2, TileType.StoneWall);
                        TrySet(ax + 3, ay + 2, TileType.StoneWall);
                        TrySet(ax, ay, TileType.Monument);
                        break;
                }
            }
        }
    }

    private void BuildWorldRoadNetwork()
    {
        var c0 = Cities[0]; // Vila de Slopia
        var c1 = Cities[1]; // Bastilha do Sol
        var c2 = Cities[2]; // Cidadela Astral

        // 1. Estrada Real Principal ligando cidade <-> cidade <-> Marco da Fronteira PvP (3 tiles de largura!)
        _roadNetwork.Add(new RoadSegment(c0.MaxX + 1, c0.Spawn.Y, c1.MinX - 1, c1.Spawn.Y, HorizontalPrimary: true, HalfWidthNearStart: 1, HalfWidthBody: 1, MeanderAmp: 3.5));
        _roadNetwork.Add(new RoadSegment(c1.MaxX + 1, c1.Spawn.Y, c2.MinX - 1, c2.Spawn.Y, HorizontalPrimary: true, HalfWidthNearStart: 1, HalfWidthBody: 1, MeanderAmp: 4.0));
        _roadNetwork.Add(new RoadSegment(c2.MaxX + 1, c2.Spawn.Y, PvpZoneSamplePos.X, PvpZoneSamplePos.Y, HorizontalPrimary: true, HalfWidthNearStart: 1, HalfWidthBody: 1, MeanderAmp: 2.5));

        // 2. Helper: conecta cada portão livre diretamente até a entrada/Waystone da estrutura REAL mais próxima naquela direção!
        (int X, int Y) FindTargetInDirection(CityHubInfo city, int dirX, int dirY)
        {
            WorldStructureInfo? best = null;
            var bestScore = double.MaxValue;

            foreach (var s in Structures.Structures)
            {
                if (s.Kind == StructureKind.City)
                    continue;

                var dx = s.CenterX - city.Spawn.X;
                var dy = s.CenterY - city.Spawn.Y;

                // Exige estar realmente na direção do portão (cone amplo direcional)
                if (dirX < 0 && dx >= -(city.MaxX - city.Spawn.X + 8)) continue;
                if (dirX > 0 && dx <= (city.MaxX - city.Spawn.X + 8)) continue;
                if (dirY < 0 && dy >= -(city.MaxY - city.Spawn.Y + 8)) continue;
                if (dirY > 0 && dy <= (city.MaxY - city.Spawn.Y + 8)) continue;

                var primaryDist = dirX != 0 ? Math.Abs(dx) : Math.Abs(dy);
                var crossDist = dirX != 0 ? Math.Abs(dy) : Math.Abs(dx);
                var score = primaryDist + (crossDist * 1.45);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = s;
                }
            }

            if (best is not null)
            {
                // Conecta à entrada sul/Waystone ou borda da estrutura destino!
                var endX = best.CenterX;
                var endY = best.WaystoneId is not null ? best.CenterY + 8 : best.CenterY + Math.Min(best.RadiusY, 6);
                return (endX, endY);
            }

            return (PvpZoneSamplePos.X, PvpZoneSamplePos.Y);
        }

        // Portão Oeste da Vila de Slopia -> liga diretamente à estrutura real mais próxima a Oeste!
        var westTarget = FindTargetInDirection(c0, -1, 0);
        _roadNetwork.Add(new RoadSegment(c0.MinX - 1, c0.Spawn.Y, westTarget.X, westTarget.Y, HorizontalPrimary: true, HalfWidthNearStart: 1, HalfWidthBody: 1, MeanderAmp: 3.5));

        // Portões Norte e Sul das 3 cidades -> cada um conecta diretamente a uma estrutura real (Masmorra, Ruína, Mina, Círculo, etc.)!
        foreach (var city in Cities)
        {
            var northTarget = FindTargetInDirection(city, 0, -1);
            _roadNetwork.Add(new RoadSegment(city.Spawn.X, city.MinY - 1, northTarget.X, northTarget.Y, HorizontalPrimary: false, HalfWidthNearStart: 1, HalfWidthBody: 1, MeanderAmp: 3.5));

            var southTarget = FindTargetInDirection(city, 0, 1);
            _roadNetwork.Add(new RoadSegment(city.Spawn.X, city.MaxY + 1, southTarget.X, southTarget.Y, HorizontalPrimary: false, HalfWidthNearStart: 1, HalfWidthBody: 1, MeanderAmp: 3.5));
        }
    }

    private bool IsOnOrganicHighway(int x, int y)
    {
        foreach (var seg in _roadNetwork)
        {
            if (seg.HorizontalPrimary)
            {
                var minX = Math.Min(seg.StartX, seg.EndX);
                var maxX = Math.Max(seg.StartX, seg.EndX);
                if (x < minX || x > maxX)
                    continue;

                var distFromStart = Math.Abs(x - seg.StartX);
                var roadY = ComputeSegmentAxis(x, seg.StartX, seg.StartY, seg.EndX, seg.EndY, seg.MeanderAmp);
                var hw = distFromStart <= 24 ? seg.HalfWidthNearStart : seg.HalfWidthBody;
                if (Math.Abs(y - roadY) <= hw)
                    return true;
            }
            else
            {
                var minY = Math.Min(seg.StartY, seg.EndY);
                var maxY = Math.Max(seg.StartY, seg.EndY);
                if (y < minY || y > maxY)
                    continue;

                var distFromStart = Math.Abs(y - seg.StartY);
                var roadX = ComputeSegmentAxis(y, seg.StartY, seg.StartX, seg.EndY, seg.EndX, seg.MeanderAmp);
                var hw = distFromStart <= 24 ? seg.HalfWidthNearStart : seg.HalfWidthBody;
                if (Math.Abs(x - roadX) <= hw)
                    return true;
            }
        }

        return false;
    }

    private static int ComputeSegmentAxis(int coord, int startCoord, int startCross, int endCoord, int endCross, double amp)
    {
        var span = Math.Abs(endCoord - startCoord);
        if (span <= 1) return startCross;

        var dStart = Math.Abs(coord - startCoord);
        var dEnd = Math.Abs(endCoord - coord);
        // Trecho reto imediato de 4 tiles na saída do portão e na chegada ao destino garante ligação perfeita!
        if (dStart <= 4) return startCross;
        if (dEnd <= 3) return endCross;

        var t = Math.Clamp((dStart - 4) / (double)Math.Max(1, span - 7), 0.0, 1.0);
        var smooth = t * t * (3.0 - 2.0 * t);
        var envelope = Math.Sin(t * Math.PI);
        var baseCross = startCross + ((endCross - startCross) * smooth);
        var meander = Math.Sin(t * Math.PI * 2.0) * amp * envelope;
        return (int)Math.Round(baseCross + meander);
    }

    private BiomeType ComputeBiomeAt(int x, int y)
    {
        foreach (var city in Cities)
        {
            if (x >= city.MinX && x <= city.MaxX && y >= city.MinY && y <= city.MaxY)
                return BiomeType.Town;
        }

        // Preserva Fronteira PvP aberta clara a leste da Cidadela Astral
        if (x >= PvpZoneSamplePos.X - 18 && x <= PvpZoneSamplePos.X + 26 &&
            y >= PvpZoneSamplePos.Y - 26 && y <= PvpZoneSamplePos.Y + 26)
            return BiomeType.PvpFrontier;

        var distFromTown = Math.Sqrt(Math.Pow(x - TownSpawn.X, 2) + Math.Pow(y - TownSpawn.Y, 2));

        // Domain Warping para fronteiras de biomas incrivelmente naturais e orgânicas!
        var warpX = (FbmNoise3(x, y, scale: 95.0, Seed ^ 0x61C88647) - 0.5) * 44.0;
        var warpY = (FbmNoise3(x + 313, y - 197, scale: 95.0, Seed ^ 0x3C6EF372) - 0.5) * 44.0;
        var wx = x + warpX;
        var wy = y + warpY;

        // Biomas EXTENSOS (~185–220 tiles de escala!) bem divididos por clima Whittaker (Temperatura × Umidade × Altitude)
        var temp = FbmNoise3(wx, wy, scale: 205.0, Seed ^ 0x13579BDF);
        var hum = FbmNoise3(wx, wy, scale: 185.0, Seed ^ 0x2468ACE1);
        var magic = FbmNoise3(wx, wy, scale: 195.0, Seed ^ 0x55AA33CC);
        var ridge = SampleMountainRidge(x, y);

        // Vale inicial amigável ao redor da Vila de Slopia (dist < 40)
        if (distFromTown < 40.0)
        {
            if (hum > 0.58) return BiomeType.Forest;
            if (temp > 0.54 && y < TownSpawn.Y) return BiomeType.CherryBlossom;
            return BiomeType.Plains;
        }

        // Zonas PvP raras muito distantes
        if (distFromTown > 220.0 && magic > 0.84 && temp is > 0.44 and < 0.72)
            return BiomeType.PvpFrontier;

        // Picos Congelados naturais em cadeias montanhosas altíssimas (Cavernas de Cristal ficam no subsolo Z=-1..-3!)
        if (ridge > 0.82 && temp < 0.36)
            return BiomeType.FrozenPeaks;

        // Divisão climática realista (Whittaker) — biomas vizinhos têm transição ecológica coerente na superfície Z=0!
        // Ambientes subterrâneos/artificiais de pedra não aparecem na superfície natural!
        if (temp < 0.30)
        {
            if (hum > 0.55) return BiomeType.FrozenPeaks;
            return BiomeType.Tundra;
        }

        if (temp < 0.63)
        {
            if (distFromTown > 125.0 && magic > 0.78) return BiomeType.ArcaneRuins;
            if (distFromTown > 85.0 && magic < 0.24) return BiomeType.CursedGraveyard;
            if (hum > 0.68) return BiomeType.Swamp;
            if (hum > 0.56) return BiomeType.MushroomGrove;
            if (hum > 0.41) return BiomeType.Forest;
            if (hum > 0.29) return BiomeType.CherryBlossom;
            return BiomeType.Plains;
        }

        // Clima quente / tropical / vulcânico (temp >= 0.63)
        if (magic > 0.73) return BiomeType.CorruptedAbyss;
        if (magic < 0.23 && temp > 0.71) return BiomeType.Volcano;
        if (magic < 0.34) return BiomeType.Ashlands;
        if (hum > 0.60) return BiomeType.Jungle;
        if (hum > 0.39) return BiomeType.Savanna;
        return BiomeType.Desert;
    }

    private TileType ComputeSurfaceTerrainTile(int x, int y, BiomeType biome)
    {
        var noise = HashNoise(x, y, Seed);
        var detail = HashNoise(x * 3 + 7, y * 5 + 13, Seed ^ 0x5A5A);

        var distFromTown = Math.Sqrt(Math.Pow(x - TownSpawn.X, 2) + Math.Pow(y - TownSpawn.Y, 2));
        var cont = SampleContinentalElevation(x, y);
        var ridge = SampleMountainRidge(x, y);
        var moisture = FbmNoise3(x, y, scale: 160.0, Seed ^ 0x2468ACE1);

        // 1. MARES & OCEANOS com fronteira NÍTIDA e contínua (DeepWater -> Water -> Praia de Areia, ZERO transição gradual salpicada!)
        // Protege o vale inicial ao redor da Vila de Slopia e as cidades para nunca ficarem submersos
        if (distFromTown > 46.0 && biome != BiomeType.PvpFrontier && biome != BiomeType.Town)
        {
            if (cont < 0.175)
                return biome is BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss ? TileType.Lava : TileType.DeepWater;
            if (cont < 0.235)
                return biome is BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss ? TileType.Lava : TileType.Water;
            if (cont < 0.268)
            {
                // Faixa costeira nítida e contínua: praia de areia (ou neve/cinza em biomas extremos)
                if (biome is BiomeType.Tundra or BiomeType.FrozenPeaks) return TileType.Snow;
                if (biome is BiomeType.Volcano or BiomeType.Ashlands) return TileType.AshGround;
                return TileType.Sand;
            }
        }

        // 2. LAGOS ORGÂNICOS (bacias naturais de baixa elevação e alta umidade no interior)
        if (distFromTown > 34.0 && cont is >= 0.285 and < 0.345 && moisture > 0.64 && biome != BiomeType.Desert && biome != BiomeType.PvpFrontier)
        {
            var lakeShape = FbmNoise3(x, y, scale: 36.0, Seed ^ 0x331199);
            if (lakeShape > 0.58)
                return biome is BiomeType.Volcano or BiomeType.CorruptedAbyss ? TileType.Lava : (lakeShape > 0.69 ? TileType.DeepWater : TileType.Water);
            if (lakeShape > 0.54 && biome is BiomeType.Plains or BiomeType.Forest or BiomeType.Savanna)
                return TileType.Sand; // Margem de areia do lago!
        }

        // 3. RIOS SINUOSOS REALISTAS (domain-warped, alargando suavemente perto de mares/lagos)
        var rxWarp = (FbmNoise3(x, y, scale: 64.0, Seed ^ 0x442211) - 0.5) * 24.0;
        var ryWarp = (FbmNoise3(x - 101, y + 73, scale: 64.0, Seed ^ 0x885522) - 0.5) * 24.0;
        var riverVal = FbmNoise3(x + rxWarp, y + ryWarp, scale: 115.0, Seed ^ 0x77771234);
        var riverHalfWidth = cont < 0.36 ? 0.024 : 0.015;
        if (distFromTown > 26.0 && Math.Abs(riverVal - 0.50) < riverHalfWidth && biome != BiomeType.PvpFrontier)
        {
            return biome is BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss
                ? TileType.Lava
                : TileType.Water;
        }

        // 4. CADEIAS MONTANHOSAS CONTÍNUAS (com desfiladeiros caminháveis e encostas!)
        if (distFromTown > 34.0 && biome != BiomeType.PvpFrontier && cont > 0.38)
        {
            if (ridge > 0.815)
            {
                // Desfiladeiros naturais permitem atravessar a cordilheira com solo natural do bioma (sem chão cinza de caverna na superfície!)
                var passNoise = FbmNoise3(x, y, scale: 28.0, Seed ^ 0x102030);
                if (passNoise > 0.72)
                    return GetDefaultDryFloorForBiome(biome);
                return ridge > 0.87 ? TileType.Cliff : TileType.Mountain;
            }
            if (ridge > 0.765 && noise > 0.62)
            {
                return TileType.Mountain; // Sopé rochoso da cadeia montanhosa
            }
        }

        // 5. FLORA E DETALHES NATURAIS COERENTES POR BIOMA
        // (ZERO salpico de tiles jogados entre biomas — a transição gradual suave acontece NO MESMO TILE via TibiaTerrainAtlas.Transitions!
        //  ZERO chão artificial de pedra/ruínas fora de cidades e estruturas reais na superfície Z=0!)
        var floraCluster = FbmNoise3(x, y, scale: 22.0, Seed ^ 0xF10AA);
        var denseGrove = floraCluster > 0.72;

        return biome switch
        {
            BiomeType.Plains => (denseGrove && noise > 0.35) || (floraCluster > 0.66 && noise > 0.80) ? TileType.Tree : (floraCluster > 0.60 && detail > 0.90 ? TileType.FlowerBed : TileType.Grass),
            BiomeType.Forest => denseGrove || (floraCluster > 0.56 && noise > 0.64) ? TileType.Tree : (floraCluster > 0.60 && detail > 0.92 ? TileType.FlowerBed : TileType.Grass),
            BiomeType.CherryBlossom => (denseGrove && noise > 0.25) || (floraCluster > 0.60 && noise > 0.70) ? TileType.Tree : (floraCluster > 0.56 && detail > 0.84 ? TileType.FlowerBed : TileType.CherryGround),
            BiomeType.MushroomGrove => (denseGrove && noise > 0.35) ? TileType.Tree : ((floraCluster > 0.66 && noise > 0.78) ? TileType.Crystal : TileType.MushroomFloor),
            BiomeType.Swamp => (denseGrove && noise > 0.42) ? TileType.Tree : (floraCluster > 0.64 && detail > 0.88 ? TileType.Tree : TileType.Swamp),
            BiomeType.Savanna => (floraCluster > 0.72 && noise > 0.78) ? TileType.Tree : TileType.SavannaGrass,
            BiomeType.Jungle => denseGrove || (floraCluster > 0.54 && noise > 0.62) ? TileType.Tree : TileType.JungleFloor,
            BiomeType.Desert => (floraCluster > 0.78 && noise > 0.84) ? TileType.Mountain : TileType.Sand,
            BiomeType.CursedGraveyard => (floraCluster > 0.66 && detail > 0.86) ? TileType.Tree : TileType.GraveyardSoil,
            BiomeType.Tundra => (denseGrove && noise > 0.32) ? TileType.Tree : ((floraCluster > 0.74 && noise > 0.82) ? TileType.Mountain : TileType.Snow),
            BiomeType.FrozenPeaks => (floraCluster > 0.66 && noise > 0.72) ? TileType.Mountain : (floraCluster > 0.62 && detail > 0.90 ? TileType.Crystal : TileType.Snow),
            BiomeType.CrystalCavern => (floraCluster > 0.64 && noise > 0.76) ? TileType.Crystal : TileType.Snow,
            BiomeType.Volcano => (floraCluster > 0.68 && noise > 0.76) ? TileType.Mountain : (floraCluster > 0.79 ? TileType.Lava : TileType.AshGround),
            BiomeType.Ashlands => (floraCluster > 0.74 && noise > 0.82) ? TileType.Mountain : (floraCluster > 0.81 ? TileType.Lava : TileType.AshGround),
            BiomeType.ArcaneRuins => (floraCluster > 0.70 && noise > 0.80) ? TileType.Crystal : TileType.GraveyardSoil,
            BiomeType.CorruptedAbyss => (floraCluster > 0.68 && noise > 0.80) ? TileType.Crystal : (floraCluster > 0.80 ? TileType.Lava : TileType.AbyssGround),
            BiomeType.PvpFrontier => (floraCluster > 0.76 && noise > 0.84) ? TileType.Mountain : (floraCluster > 0.70 && detail > 0.90 ? TileType.Crystal : TileType.PvpGround),
            _ => TileType.Grass
        };
    }

    private static TileType GetDefaultDryFloorForBiome(BiomeType biome) => biome switch
    {
        BiomeType.Town => TileType.TownFloor,
        BiomeType.Desert => TileType.Sand,
        BiomeType.Savanna => TileType.SavannaGrass,
        BiomeType.Swamp => TileType.Swamp,
        BiomeType.Tundra or BiomeType.FrozenPeaks or BiomeType.CrystalCavern => TileType.Snow,
        BiomeType.CherryBlossom => TileType.CherryGround,
        BiomeType.MushroomGrove => TileType.MushroomFloor,
        BiomeType.CursedGraveyard or BiomeType.ArcaneRuins => TileType.GraveyardSoil,
        BiomeType.Jungle => TileType.JungleFloor,
        BiomeType.Volcano or BiomeType.Ashlands => TileType.AshGround,
        BiomeType.CorruptedAbyss => TileType.AbyssGround,
        BiomeType.PvpFrontier => TileType.PvpGround,
        _ => TileType.Grass
    };

    private void SanitizeSurfaceWaterAndLavaSpecks(WorldChunk chunk, int startX, int startY)
    {
        // Copia estado inicial para checagem consistente sem cascata artificial
        var snapshot = (TileType[,])chunk.Tiles.Clone();

        TileType SampleSurface(int lx, int ly)
        {
            if (lx >= 0 && lx < ChunkSize && ly >= 0 && ly < ChunkSize)
                return snapshot[lx, ly];
            var wx = startX + lx;
            var wy = startY + ly;
            return ComputeSurfaceTerrainTile(wx, wy, ComputeBiomeAt(wx, wy));
        }

        for (var ly = 0; ly < ChunkSize; ly++)
        {
            for (var lx = 0; lx < ChunkSize; lx++)
            {
                var t = snapshot[lx, ly];
                if (t is TileType.Water or TileType.DeepWater)
                {
                    var waterNeighbors = 0;
                    if (SampleSurface(lx - 1, ly) is TileType.Water or TileType.DeepWater or TileType.Bridge) waterNeighbors++;
                    if (SampleSurface(lx + 1, ly) is TileType.Water or TileType.DeepWater or TileType.Bridge) waterNeighbors++;
                    if (SampleSurface(lx, ly - 1) is TileType.Water or TileType.DeepWater or TileType.Bridge) waterNeighbors++;
                    if (SampleSurface(lx, ly + 1) is TileType.Water or TileType.DeepWater or TileType.Bridge) waterNeighbors++;

                    // Nenhum tile de água isolado/salpicado em terra seca (exige continuidade real de rio/lago/mar!)
                    if (waterNeighbors <= 1)
                    {
                        chunk.Tiles[lx, ly] = GetDefaultDryFloorForBiome(chunk.Biomes[lx, ly]);
                    }
                }
                else if (t == TileType.Lava)
                {
                    var lavaNeighbors = 0;
                    if (SampleSurface(lx - 1, ly) is TileType.Lava or TileType.Bridge) lavaNeighbors++;
                    if (SampleSurface(lx + 1, ly) is TileType.Lava or TileType.Bridge) lavaNeighbors++;
                    if (SampleSurface(lx, ly - 1) is TileType.Lava or TileType.Bridge) lavaNeighbors++;
                    if (SampleSurface(lx, ly + 1) is TileType.Lava or TileType.Bridge) lavaNeighbors++;

                    if (lavaNeighbors <= 1)
                    {
                        chunk.Tiles[lx, ly] = GetDefaultDryFloorForBiome(chunk.Biomes[lx, ly]);
                    }
                }
            }
        }
    }

    private void SanitizeChunkDoors(WorldChunk chunk, int z, int startX, int startY)
    {
        static bool IsWallLike(TileType t) =>
            t is TileType.StoneWall or TileType.WoodWall or TileType.CaveWall or TileType.Palisade or TileType.Door;

        static bool IsClearForDoorPassage(TileType t) =>
            TileGlyphs.IsWalkable(t) && t is not (TileType.StairsUp or TileType.StairsDown);

        TileType ReadNeighbor(int lx, int ly)
        {
            if (lx >= 0 && lx < ChunkSize && ly >= 0 && ly < ChunkSize)
                return chunk.Tiles[lx, ly];
            var wx = startX + lx;
            var wy = startY + ly;
            if (Structures.TryGetStaticTile(wx, wy, z, out var st))
                return st;
            return z == 0
                ? ComputeSurfaceTerrainTile(wx, wy, ComputeBiomeAt(wx, wy))
                : ComputeBaseNonSurfaceTileForValidation(wx, wy, z);
        }

        void ClearPassageTile(int lx, int ly)
        {
            if (lx < 0 || lx >= ChunkSize || ly < 0 || ly >= ChunkSize)
                return;
            var cur = chunk.Tiles[lx, ly];
            if (IsClearForDoorPassage(cur))
                return;
            chunk.Tiles[lx, ly] = cur is TileType.Water or TileType.DeepWater or TileType.Lava
                ? TileType.Bridge
                : (chunk.Biomes[lx, ly] == BiomeType.Town ? TileType.TownFloor : TileType.Road);
        }

        for (var ly = 0; ly < ChunkSize; ly++)
        {
            for (var lx = 0; lx < ChunkSize; lx++)
            {
                if (chunk.Tiles[lx, ly] != TileType.Door)
                    continue;

                var n = ReadNeighbor(lx, ly - 1);
                var s = ReadNeighbor(lx, ly + 1);
                var w = ReadNeighbor(lx - 1, ly);
                var e = ReadNeighbor(lx + 1, ly);

                var horizWall = IsWallLike(w) || IsWallLike(e);
                var vertWall = IsWallLike(n) || IsWallLike(s);

                if (horizWall && !vertWall)
                {
                    // Porta em parede horizontal: passagem deve ser Norte <-> Sul!
                    var nBlockedByWallOrSea = IsWallLike(n) || n is TileType.DeepWater or TileType.VoidAir;
                    var sBlockedByWallOrSea = IsWallLike(s) || s is TileType.DeepWater or TileType.VoidAir;
                    if (nBlockedByWallOrSea || sBlockedByWallOrSea)
                    {
                        chunk.Tiles[lx, ly] = (w == TileType.WoodWall || e == TileType.WoodWall) ? TileType.WoodWall : TileType.StoneWall;
                    }
                    else
                    {
                        ClearPassageTile(lx, ly - 1);
                        ClearPassageTile(lx, ly + 1);
                    }
                }
                else if (vertWall && !horizWall)
                {
                    // Porta em parede vertical: passagem deve ser Oeste <-> Leste!
                    var wBlockedByWallOrSea = IsWallLike(w) || w is TileType.DeepWater or TileType.VoidAir;
                    var eBlockedByWallOrSea = IsWallLike(e) || e is TileType.DeepWater or TileType.VoidAir;
                    if (wBlockedByWallOrSea || eBlockedByWallOrSea)
                    {
                        chunk.Tiles[lx, ly] = (n == TileType.WoodWall || s == TileType.WoodWall) ? TileType.WoodWall : TileType.StoneWall;
                    }
                    else
                    {
                        ClearPassageTile(lx - 1, ly);
                        ClearPassageTile(lx + 1, ly);
                    }
                }
                else
                {
                    // Caso especial (porta de 3 tiles de largura ou quina): exige pelo menos 1 eixo (N+S ou W+E) totalmente livre!
                    var nsFree = IsClearForDoorPassage(n) && IsClearForDoorPassage(s);
                    var ewFree = IsClearForDoorPassage(w) && IsClearForDoorPassage(e);
                    if (!nsFree && !ewFree)
                    {
                        if (!IsWallLike(n) && !IsWallLike(s) && n is not (TileType.DeepWater or TileType.VoidAir) && s is not (TileType.DeepWater or TileType.VoidAir))
                        {
                            ClearPassageTile(lx, ly - 1);
                            ClearPassageTile(lx, ly + 1);
                        }
                        else if (!IsWallLike(w) && !IsWallLike(e) && w is not (TileType.DeepWater or TileType.VoidAir) && e is not (TileType.DeepWater or TileType.VoidAir))
                        {
                            ClearPassageTile(lx - 1, ly);
                            ClearPassageTile(lx + 1, ly);
                        }
                        else
                        {
                            chunk.Tiles[lx, ly] = TileType.StoneWall;
                        }
                    }
                }
            }
        }
    }

    private double SampleContinentalElevation(double x, double y) =>
        FbmNoise3(x, y, scale: 250.0, Seed ^ 0x1A2B3C4D);

    private double SampleMountainRidge(double x, double y)
    {
        var wx = x + (FbmNoise3(x, y, scale: 80.0, Seed ^ 0x717171) - 0.5) * 32.0;
        var wy = y + (FbmNoise3(x + 97, y - 41, scale: 80.0, Seed ^ 0x828282) - 0.5) * 32.0;
        var n = FbmNoise3(wx, wy, scale: 155.0, Seed ^ 0x5512AA34);
        // Ridged multifractal: picos agudos formando cordilheiras contínuas!
        return 1.0 - Math.Abs((n * 2.0) - 1.0);
    }

    private bool IsMountainRangeAt(int x, int y) =>
        SampleMountainRidge(x, y) > 0.79 && SampleContinentalElevation(x, y) > 0.42;

    private static double FbmNoise3(double x, double y, double scale, int seed)
    {
        var n1 = SmoothValueNoise(x / scale, y / scale, seed);
        var n2 = SmoothValueNoise(x / (scale * 0.48), y / (scale * 0.48), seed ^ 0x3C6EF372);
        var n3 = SmoothValueNoise(x / (scale * 0.23), y / (scale * 0.23), seed ^ 0x6A09E667);
        return (n1 * 0.62) + (n2 * 0.26) + (n3 * 0.12);
    }

    private static double SmoothValueNoise(double x, double y, int seed)
    {
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        var u = fx * fx * (3.0 - 2.0 * fx);
        var v = fy * fy * (3.0 - 2.0 * fy);

        var v00 = HashNoise(x0, y0, seed);
        var v10 = HashNoise(x0 + 1, y0, seed);
        var v01 = HashNoise(x0, y0 + 1, seed);
        var v11 = HashNoise(x0 + 1, y0 + 1, seed);

        var top = v00 + (v10 - v00) * u;
        var bot = v01 + (v11 - v01) * u;
        return top + (bot - top) * v;
    }

    private static double HashNoise(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0xFFFF) / 65535.0;
        }
    }

    private static int FloorDiv(int value, int divisor)
    {
        var q = value / divisor;
        var r = value % divisor;
        if (r != 0 && (value < 0) != (divisor < 0))
            q--;
        return q;
    }

    private static int FloorMod(int value, int divisor)
    {
        var r = value % divisor;
        return r < 0 ? r + divisor : r;
    }

    public static string GetBiomeLabelPtBr(BiomeType biome) => biome switch
    {
        BiomeType.Town => "Cidade Segura",
        BiomeType.Plains => "Planicies Verdes",
        BiomeType.CherryBlossom => "Bosque das Cerejeiras",
        BiomeType.Forest => "Floresta Ancestral",
        BiomeType.MushroomGrove => "Floresta de Cogumelos",
        BiomeType.Swamp => "Pantano Sombrio",
        BiomeType.Savanna => "Savana Dourada",
        BiomeType.Jungle => "Selva Tropical",
        BiomeType.Desert => "Deserto Escaldante",
        BiomeType.CursedGraveyard => "Cemiterio Amaldicoado",
        BiomeType.Tundra => "Tundra Glacial",
        BiomeType.FrozenPeaks => "Picos Congelados",
        BiomeType.CrystalCavern => "Campos de Cristal",
        BiomeType.Volcano => "Montanhas Vulcanicas",
        BiomeType.Ashlands => "Terras de Cinza",
        BiomeType.ArcaneRuins => "Ruinas Arcanas",
        BiomeType.CorruptedAbyss => "Abismo Corrompido",
        BiomeType.PvpFrontier => "Fronteira PvP Aberta",
        _ => "Terras de Slopia"
    };
}
