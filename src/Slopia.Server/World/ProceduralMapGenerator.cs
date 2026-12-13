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
/// Gerador procedural INFINITO multi-andar (Z = -2..+2 estilo Tibia) baseado em chunks 32×32:
/// - Geografia continental realista: mares (DeepWater/Water), praias, lagos orgânicos, rios sinuosos e cadeias montanhosas contínuas
/// - 18 biomas extensos e bem divididos via clima (Temperatura × Umidade × Elevação) com Domain Warping e transições suaves nas bordas
/// - 3 Cidades elaboradas multi-andar, 10 Masmorras físicas integradas ao mapa (sem portal!), 4 Raides Endgame físicas,
///   Ruínas de Cidades, 12 Estruturas de homenagem a animes/jogos, Estruturas extras de ambientação e Aldeias de Inimigos dinâmicas!
/// </summary>
public sealed class ProceduralMapGenerator
{
    public const int ChunkSize = WorldChunk.Size;
    public const int MinZ = -2;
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

    private readonly ConcurrentDictionary<(int Cx, int Cy, int Z), WorldChunk> _chunks = new();
    private readonly ConcurrentDictionary<(int X, int Y, int Z), TileType> _dynamicTileOverrides = new();
    private readonly ConcurrentDictionary<(int X, int Y, int Z), GridPos3D> _dynamicStairLinks = new();
    private readonly Dictionary<(int X, int Y, int Z), TileType> _accessibilityTileOverrides = new();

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
        PvpZoneSamplePos = new GridPos(EasternCitySpawn.X + 40, EasternCitySpawn.Y);

        // Garante que PvpZoneSamplePos e arredores imediatos sejam caminháveis
        for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
                _dynamicTileOverrides[(PvpZoneSamplePos.X + dx, PvpZoneSamplePos.Y + dy, 0)] = TileType.PvpGround;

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
    }

    public void ClearDynamicTile(int x, int y, int z)
    {
        _dynamicTileOverrides.TryRemove((x, y, Math.Clamp(z, MinZ, MaxZ)), out _);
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

    public string GetRegionNameAt(int x, int y, int z = 0)
    {
        var structure = Structures.FindStructureAt(x, y, z);
        if (structure is not null)
        {
            return z == 0 ? structure.Name : $"{structure.Name} ({TileGlyphs.FormatFloorLabel(z)})";
        }

        foreach (var c in Cities)
        {
            if (x >= c.MinX && x <= c.MaxX && y >= c.MinY && y <= c.MaxY)
                return z == 0 ? c.Name : $"{c.Name} ({TileGlyphs.FormatFloorLabel(z)})";
        }

        var biomeLabel = GetBiomeLabelPtBr(GetBiome(x, y, z));
        return z == 0 ? biomeLabel : $"{biomeLabel} ({TileGlyphs.FormatFloorLabel(z)})";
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

        // Estruturas procedurais menores em regiões distantes do mundo infinito (ruínas, criptas Z=-1, santuários!)
        if (Math.Abs(cx) >= 4 || Math.Abs(cy) >= 4)
        {
            StampDistantProceduralStructure(chunk, cx, cy, z, startX, startY);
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
        var threshold = z == -1 ? 0.65 : 0.70;
        if (caveNoise > threshold)
        {
            var detail = HashNoise(wx * 5 + z, wy * 7 - z, Seed ^ 0x9999);
            if (z == -2 && detail > 0.93)
                return surfaceBiome is BiomeType.Volcano or BiomeType.Ashlands ? TileType.Lava : TileType.Crystal;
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
                chunk.Biomes[lx, ly] = surfaceBiome == BiomeType.Town ? BiomeType.Town : surfaceBiome;

                // Cavernas orgânicas naturais no subsolo usando FBM de caverna!
                var caveNoise = FbmNoise3(wx + (z * 97), wy - (z * 53), scale: 26.0, Seed ^ 0x51F2A3);
                var threshold = z == -1 ? 0.65 : 0.70;
                if (caveNoise > threshold)
                {
                    var detail = HashNoise(wx * 5 + z, wy * 7 - z, Seed ^ 0x9999);
                    if (z == -2 && detail > 0.93)
                        chunk.Tiles[lx, ly] = surfaceBiome is BiomeType.Volcano or BiomeType.Ashlands ? TileType.Lava : TileType.Crystal;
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

    private void StampDistantProceduralStructure(WorldChunk chunk, int cx, int cy, int z, int startX, int startY)
    {
        // A cada super-região 6×6 chunks em terras distantes, gera organicamente uma Ruína/Masmorra menor integrada (Z=0 -> Z=-1) ou Santuário!
        if (FloorMod(cx, 6) != 0 || FloorMod(cy, 6) != 0)
            return;

        var h = HashNoise(cx * 29 + 7, cy * 43 + 13, Seed ^ 0x7E37);
        if (h < 0.62)
            return;

        var localCx = 16;
        var localCy = 16;
        if (chunk.Biomes[localCx, localCy] == BiomeType.Town)
            return;

        // Nunca sobrepõe estruturas fixas catalogadas do mundo
        if (Structures.FindStructureAt(startX + localCx, startY + localCy, 0) is not null)
            return;

        // Garante acesso mínimo caso o terreno local esteja cercado por água/montanha
        if (z == 0 && !TileGlyphs.IsWalkable(chunk.Tiles[localCx, localCy + 5]))
        {
            var approach = chunk.Tiles[localCx, localCy + 5];
            chunk.Tiles[localCx, localCy + 5] = approach is TileType.Water or TileType.DeepWater or TileType.Lava
                ? TileType.Bridge
                : TileType.Road;
        }

        if (h > 0.72)
        {
            // Masmorra / Cripta procedural integrada (Z=0 fachada + '>' descendo para Z=-1 câmara de tesouro!)
            if (z == 0)
            {
                for (var dy = -4; dy <= 4; dy++)
                {
                    for (var dx = -4; dx <= 4; dx++)
                    {
                        var border = Math.Abs(dx) == 4 || Math.Abs(dy) == 4;
                        chunk.Tiles[localCx + dx, localCy + dy] = border ? TileType.StoneWall : TileType.RuinsFloor;
                    }
                }
                chunk.Tiles[localCx, localCy + 4] = TileType.Door;
                chunk.Tiles[localCx, localCy] = TileType.StairsDown;
                chunk.Tiles[localCx - 2, localCy - 2] = TileType.Monument;
            }
            else if (z == -1)
            {
                for (var dy = -7; dy <= 7; dy++)
                {
                    for (var dx = -7; dx <= 7; dx++)
                    {
                        var border = Math.Abs(dx) == 7 || Math.Abs(dy) == 7;
                        chunk.Tiles[localCx + dx, localCy + dy] = border ? TileType.CaveWall : TileType.DungeonFloor;
                    }
                }
                chunk.Tiles[localCx, localCy] = TileType.StairsUp;
                chunk.Tiles[localCx, localCy - 4] = TileType.TreasureChest;
                chunk.Tiles[localCx - 3, localCy] = TileType.TrapTile;
                chunk.Tiles[localCx + 3, localCy] = TileType.TrapTile;
            }
        }
        else if (z == 0)
        {
            // Ruína antiga / Santuário de estrada na superfície
            for (var dy = -3; dy <= 3; dy++)
            {
                for (var dx = -3; dx <= 3; dx++)
                {
                    var corner = Math.Abs(dx) == 3 && Math.Abs(dy) == 3;
                    chunk.Tiles[localCx + dx, localCy + dy] = corner ? TileType.StoneWall : TileType.RuinsFloor;
                }
            }
            chunk.Tiles[localCx, localCy] = h > 0.58 ? TileType.Altar : TileType.Campfire;
            chunk.Tiles[localCx + 2, localCy] = TileType.TreasureChest;
        }
    }

    private bool IsOnOrganicHighway(int x, int y)
    {
        var c0 = Cities[0]; // Vila de Slopia
        var c1 = Cities[1]; // Bastilha do Sol
        var c2 = Cities[2]; // Cidadela Astral

        // 1. Estrada Real principal conectada DIRETAMENTE aos portões Leste/Oeste de cada cidade (ZERO degrau na saída!)
        if (x > c0.MaxX && x < c1.MinX)
        {
            var roadY = ComputeSegmentHighwayY(x, c0.MaxX + 1, c0.Spawn.Y, c1.MinX - 1, c1.Spawn.Y, amp: 3.5);
            if (Math.Abs(y - roadY) <= 1)
                return true;
        }
        else if (x > c1.MaxX && x < c2.MinX)
        {
            var roadY = ComputeSegmentHighwayY(x, c1.MaxX + 1, c1.Spawn.Y, c2.MinX - 1, c2.Spawn.Y, amp: 4.0);
            if (Math.Abs(y - roadY) <= 1)
                return true;
        }
        else if (x > c2.MaxX && x <= c2.MaxX + 55)
        {
            var dx = x - (c2.MaxX + 1);
            var eastY = c2.Spawn.Y + (dx <= 4 ? 0 : (int)Math.Round(Math.Sin((dx - 4) * 0.045) * 4.0));
            if (Math.Abs(y - eastY) <= 1)
                return true;
        }

        // 2. Estrada Oeste saindo alinhada do Portão Oeste da Vila de Slopia (c0.MinX - 1)
        if (x < c0.MinX && x >= c0.MinX - 140)
        {
            var dx = (c0.MinX - 1) - x;
            var westY = c0.Spawn.Y + (dx <= 4 ? 0 : (int)Math.Round(Math.Sin((dx - 4) * 0.042) * 5.0));
            if (dx <= 24 ? Math.Abs(y - westY) <= 1 : (y == westY || y == westY + 1))
                return true;
        }

        // 3. Estradas Norte/Sul saindo perfeitamente alinhadas dos portões Norte (MinY-1) e Sul (MaxY+1) das 3 cidades!
        foreach (var city in Cities)
        {
            if (y < city.MinY && y >= city.MinY - 130)
            {
                var dist = (city.MinY - 1) - y;
                var curveX = city.Spawn.X + (dist <= 4 ? 0 : (int)Math.Round(Math.Sin((dist - 4) * 0.045) * 4.5));
                if (dist <= 24 ? Math.Abs(x - curveX) <= 1 : (x == curveX || x == curveX + 1))
                    return true;
            }
            else if (y > city.MaxY && y <= city.MaxY + 130)
            {
                var dist = y - (city.MaxY + 1);
                var curveX = city.Spawn.X + (dist <= 4 ? 0 : (int)Math.Round(Math.Sin((dist - 4) * 0.045) * 4.5));
                if (dist <= 24 ? Math.Abs(x - curveX) <= 1 : (x == curveX || x == curveX + 1))
                    return true;
            }
        }

        return false;
    }

    private static int ComputeSegmentHighwayY(int x, int startX, int startY, int endX, int endY, double amp)
    {
        var span = Math.Max(1, endX - startX);
        var dxStart = x - startX;
        var dxEnd = endX - x;
        // Trecho reto imediato de 4 tiles na saída de cada portão garante ligação perfeita!
        if (dxStart <= 3) return startY;
        if (dxEnd <= 3) return endY;

        var t = Math.Clamp((dxStart - 3) / (double)Math.Max(1, span - 6), 0.0, 1.0);
        var smooth = t * t * (3.0 - 2.0 * t);
        var envelope = Math.Sin(t * Math.PI); // Garante sin=0 nas duas extremidades!
        var baseY = startY + ((endY - startY) * smooth);
        var meander = Math.Sin(t * Math.PI * 2.0) * amp * envelope;
        return (int)Math.Round(baseY + meander);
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

        // Picos Congelados / Cavernas de Cristal naturais em cadeias montanhosas altíssimas
        if (ridge > 0.82 && temp < 0.36)
            return BiomeType.FrozenPeaks;
        if (ridge > 0.84 && magic > 0.68)
            return BiomeType.CrystalCavern;

        // Divisão climática realista (Whittaker) — biomas vizinhos têm transição ecológica coerente!
        if (temp < 0.30)
        {
            if (magic > 0.67) return BiomeType.CrystalCavern;
            if (hum > 0.55) return BiomeType.FrozenPeaks;
            return BiomeType.Tundra;
        }

        if (temp < 0.63)
        {
            if (magic > 0.73) return BiomeType.ArcaneRuins;
            if (magic < 0.24) return BiomeType.CursedGraveyard;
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

        // 1. MARES & OCEANOS com formatos realistas (DeepWater -> Water -> Praia de Areia!)
        // Protege o vale inicial ao redor da Vila de Slopia e as cidades para nunca ficarem submersos
        if (distFromTown > 46.0 && biome != BiomeType.PvpFrontier && biome != BiomeType.Town)
        {
            if (cont < 0.17)
                return biome is BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss ? TileType.Lava : TileType.DeepWater;
            if (cont < 0.235)
                return biome is BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss ? TileType.Lava : TileType.Water;
            if (cont < 0.268)
            {
                // Faixa costeira natural: praia de areia (ou neve/cinza em biomas extremos)
                if (biome is BiomeType.Tundra or BiomeType.FrozenPeaks) return TileType.Snow;
                if (biome is BiomeType.Volcano or BiomeType.Ashlands) return TileType.AshGround;
                return TileType.Sand;
            }
        }

        // 2. LAGOS ORGÂNICOS (bacias naturais de baixa elevação e alta umidade)
        if (distFromTown > 32.0 && cont is >= 0.27 and < 0.345 && moisture > 0.63 && biome != BiomeType.Desert && biome != BiomeType.PvpFrontier)
        {
            var lakeShape = FbmNoise3(x, y, scale: 36.0, Seed ^ 0x331199);
            if (lakeShape > 0.56)
                return biome is BiomeType.Volcano or BiomeType.CorruptedAbyss ? TileType.Lava : (lakeShape > 0.68 ? TileType.DeepWater : TileType.Water);
            if (lakeShape > 0.52 && biome is BiomeType.Plains or BiomeType.Forest or BiomeType.Savanna)
                return TileType.Sand; // Margem de areia do lago!
        }

        // 3. RIOS SINUOSOS REALISTAS (domain-warped, alargando suavemente perto de mares/lagos)
        var rxWarp = (FbmNoise3(x, y, scale: 64.0, Seed ^ 0x442211) - 0.5) * 24.0;
        var ryWarp = (FbmNoise3(x - 101, y + 73, scale: 64.0, Seed ^ 0x885522) - 0.5) * 24.0;
        var riverVal = FbmNoise3(x + rxWarp, y + ryWarp, scale: 115.0, Seed ^ 0x77771234);
        var riverHalfWidth = cont < 0.36 ? 0.024 : 0.015;
        if (distFromTown > 22.0 && Math.Abs(riverVal - 0.50) < riverHalfWidth && biome != BiomeType.PvpFrontier)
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
                // Desfiladeiros naturais permitem atravessar a cordilheira sem ficar preso!
                var passNoise = FbmNoise3(x, y, scale: 28.0, Seed ^ 0x102030);
                if (passNoise > 0.72)
                    return TileType.CaveFloor; // Trilha de montanha!
                return ridge > 0.87 ? TileType.Cliff : TileType.Mountain;
            }
            if (ridge > 0.765 && noise > 0.62)
            {
                return TileType.Mountain; // Sopé rochoso da cadeia montanhosa
            }
        }

        // 5. TRANSIÇÃO SUAVE ENTRE BIOMAS (blend orgânico nas bordas!)
        var effectiveBiome = biome;
        if (noise > 0.55)
        {
            // Amostra um vizinho a 6 tiles na direção pseudo-aleatória: se for outro bioma selvagem, mistura suavemente o solo!
            var offX = ((x * 13 + y * 7) & 1) == 0 ? 6 : -6;
            var offY = ((x * 5 + y * 11) & 1) == 0 ? 6 : -6;
            var neighbor = ComputeBiomeAt(x + offX, y + offY);
            if (neighbor != biome && neighbor != BiomeType.Town && neighbor != BiomeType.PvpFrontier)
            {
                var blendNoise = HashNoise(x * 7 + 3, y * 11 + 5, Seed ^ 0xB1E4D);
                if (blendNoise > 0.58)
                    effectiveBiome = neighbor;
            }
        }

        // 6. FLORA E DETALHES NATURAIS POR BIOMA (bosques orgânicos com clareiras respiráveis + aglomerados 2×2 para árvores/montanhas gigantes!)
        var floraCluster = FbmNoise3(x, y, scale: 22.0, Seed ^ 0xF10AA);
        var denseGrove = floraCluster > 0.72; // Permite formação orgânica de bosques densos 2×2 (árvores colossais!) mantendo clareiras limpas!

        return effectiveBiome switch
        {
            BiomeType.Plains => (denseGrove && noise > 0.35) || (floraCluster > 0.66 && noise > 0.80) ? TileType.Tree : (detail > 0.965 ? TileType.FlowerBed : TileType.Grass),
            BiomeType.Forest => denseGrove || (floraCluster > 0.56 && noise > 0.64) ? TileType.Tree : (detail > 0.97 ? TileType.FlowerBed : TileType.Grass),
            BiomeType.CherryBlossom => (denseGrove && noise > 0.25) || (floraCluster > 0.60 && noise > 0.70) ? TileType.Tree : (detail > 0.92 ? TileType.FlowerBed : TileType.CherryGround),
            BiomeType.MushroomGrove => (denseGrove && noise > 0.35) ? TileType.Tree : ((floraCluster > 0.65 && noise > 0.78) ? TileType.Crystal : (detail > 0.94 ? TileType.Water : TileType.MushroomFloor)),
            BiomeType.Swamp => (denseGrove && noise > 0.42) ? TileType.Tree : ((floraCluster > 0.68 && noise > 0.76) ? TileType.Water : (detail > 0.91 ? TileType.Tree : TileType.Swamp)),
            BiomeType.Savanna => (floraCluster > 0.72 && noise > 0.78) ? TileType.Tree : (detail > 0.97 ? TileType.Mountain : TileType.SavannaGrass),
            BiomeType.Jungle => denseGrove || (floraCluster > 0.54 && noise > 0.62) ? TileType.Tree : (detail > 0.96 ? TileType.Water : TileType.JungleFloor),
            BiomeType.Desert => (floraCluster > 0.76 && noise > 0.82) ? TileType.Mountain : TileType.Sand,
            BiomeType.CursedGraveyard => (floraCluster > 0.74 && noise > 0.84) ? TileType.StoneWall : (detail > 0.92 ? TileType.Tree : TileType.GraveyardSoil),
            BiomeType.Tundra => (denseGrove && noise > 0.32) ? TileType.Tree : ((floraCluster > 0.72 && noise > 0.80) ? TileType.Mountain : TileType.Snow),
            BiomeType.FrozenPeaks => (floraCluster > 0.64 && noise > 0.70) ? TileType.Mountain : (detail > 0.93 ? TileType.Crystal : TileType.Snow),
            BiomeType.CrystalCavern => (floraCluster > 0.64 && noise > 0.76) ? TileType.Crystal : (detail > 0.92 ? TileType.Mountain : TileType.RuinsFloor),
            BiomeType.Volcano => (floraCluster > 0.66 && noise > 0.74) ? TileType.Mountain : (detail > 0.90 ? TileType.Lava : TileType.AshGround),
            BiomeType.Ashlands => (floraCluster > 0.72 && noise > 0.80) ? TileType.Mountain : (detail > 0.93 ? TileType.Lava : TileType.AshGround),
            BiomeType.ArcaneRuins => (floraCluster > 0.70 && noise > 0.80) ? TileType.Crystal : (detail > 0.92 ? TileType.StoneWall : TileType.RuinsFloor),
            BiomeType.CorruptedAbyss => (floraCluster > 0.68 && noise > 0.80) ? TileType.Crystal : (detail > 0.90 ? TileType.Lava : TileType.AbyssGround),
            BiomeType.PvpFrontier => (floraCluster > 0.74 && noise > 0.84) ? TileType.Mountain : (detail > 0.93 ? TileType.Crystal : TileType.PvpGround),
            _ => TileType.Grass
        };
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
