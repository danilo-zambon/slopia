using System.Collections.Concurrent;
using Slopia.Core.Models;

namespace Slopia.Server.World;

public sealed record CityHubInfo(string Id, string Name, GridPos Spawn, int MinX, int MaxX, int MinY, int MaxY);

internal sealed class WorldChunk
{
    public const int Size = 32;
    public required int ChunkX { get; init; }
    public required int ChunkY { get; init; }
    public TileType[,] Tiles { get; } = new TileType[Size, Size];
    public BiomeType[,] Biomes { get; } = new BiomeType[Size, Size];
}

/// <summary>
/// Gerador procedural INFINITO baseado em chunks 32×32 (estilo Minecraft) via Seed determinística:
/// - 18 biomas distintos (Cidade Segura + 17 biomas selvagens/PvP) com grandes escalas orgânicas (~90-160 tiles)
/// - Chunks gerados sob demanda em qualquer direção (coordenadas positivas e negativas ilimitadas!)
/// - Preserva as 3 Cidades Seguras centrais (Vila de Slopia, Bastilha do Sol, Cidadela Astral),
///   Estradas Reais, Pontes e Portais de Masmorra procedurais pelo mundo infinito
/// </summary>
public sealed class ProceduralMapGenerator
{
    public const int ChunkSize = WorldChunk.Size;

    public string ZoneName { get; } = "Mundo Infinito de Slopia";
    public int Width { get; }
    public int Height { get; }
    public int Seed { get; }
    public GridPos TownSpawn { get; }
    public GridPos CentralCitySpawn { get; }
    public GridPos EasternCitySpawn { get; }
    public GridPos PvpZoneSamplePos { get; }
    public IReadOnlyList<CityHubInfo> Cities { get; }

    private readonly ConcurrentDictionary<(int Cx, int Cy), WorldChunk> _chunks = new();
    private readonly ConcurrentDictionary<GridPos, int> _portalBrackets = new();

    public int GeneratedChunkCount => _chunks.Count;

    public ProceduralMapGenerator(int seed = 1337, int width = 180, int height = 104)
    {
        Seed = seed;
        Width = width;
        Height = height;

        var midY = height / 2;
        TownSpawn = new GridPos(12, midY);
        CentralCitySpawn = new GridPos(Math.Min(width - 30, 86), midY);
        EasternCitySpawn = new GridPos(Math.Min(width - 22, 140), midY);
        PvpZoneSamplePos = new GridPos(width - 10, midY);

        Cities =
        [
            new("vila_slopia", "Vila de Slopia", TownSpawn, 4, 20, Math.Max(2, midY - 8), Math.Min(height - 3, midY + 8)),
            new("bastilha_sol", "Bastilha do Sol", CentralCitySpawn, CentralCitySpawn.X - 7, CentralCitySpawn.X + 7, Math.Max(2, midY - 6), Math.Min(height - 3, midY + 6)),
            new("cidadela_astral", "Cidadela Astral", EasternCitySpawn, EasternCitySpawn.X - 6, EasternCitySpawn.X + 6, Math.Max(2, midY - 6), Math.Min(height - 3, midY + 6))
        ];

        // Pré-gera os chunks do continente inicial (0..Width, 0..Height) para resposta instantânea no arranque
        var maxCx = FloorDiv(Width - 1, ChunkSize);
        var maxCy = FloorDiv(Height - 1, ChunkSize);
        for (var cy = 0; cy <= maxCy; cy++)
        {
            for (var cx = 0; cx <= maxCx; cx++)
            {
                GetOrCreateChunk(cx, cy);
            }
        }
    }

    public TileType GetTile(int x, int y)
    {
        var cx = FloorDiv(x, ChunkSize);
        var cy = FloorDiv(y, ChunkSize);
        var chunk = GetOrCreateChunk(cx, cy);
        return chunk.Tiles[FloorMod(x, ChunkSize), FloorMod(y, ChunkSize)];
    }

    public BiomeType GetBiome(int x, int y)
    {
        var cx = FloorDiv(x, ChunkSize);
        var cy = FloorDiv(y, ChunkSize);
        var chunk = GetOrCreateChunk(cx, cy);
        return chunk.Biomes[FloorMod(x, ChunkSize), FloorMod(y, ChunkSize)];
    }

    public bool IsWalkable(int x, int y) => TileGlyphs.IsWalkable(GetTile(x, y));

    public ZoneType GetZoneType(int x, int y)
    {
        var biome = GetBiome(x, y);
        return biome switch
        {
            BiomeType.Town => ZoneType.SafeTown,
            BiomeType.PvpFrontier => ZoneType.OpenPvp,
            _ => ZoneType.WildPve
        };
    }

    /// <summary>
    /// Extrai uma janela retangular de tiles ao redor de qualquer coordenada (positiva ou negativa)
    /// do mundo infinito, gerando chunks sob demanda conforme o jogador desbrava o mapa!
    /// </summary>
    public (int OriginX, int OriginY, string[] Rows) GetViewportTiles(int centerX, int centerY, int viewWidth = 52, int viewHeight = 40)
    {
        var originX = centerX - (viewWidth / 2);
        var originY = centerY - (viewHeight / 2);
        var rows = new string[viewHeight];
        var lineBuf = new char[viewWidth];

        for (var ry = 0; ry < viewHeight; ry++)
        {
            var wy = originY + ry;
            for (var rx = 0; rx < viewWidth; rx++)
            {
                lineBuf[rx] = TileGlyphs.ToChar(GetTile(originX + rx, wy));
            }
            rows[ry] = new string(lineBuf);
        }

        return (originX, originY, rows);
    }

    public int GetDungeonBracketForPortal(int x, int y)
    {
        if (_portalBrackets.TryGetValue(new GridPos(x, y), out var bracket))
            return bracket;

        var dist = Math.Sqrt(Math.Pow(x - TownSpawn.X, 2) + Math.Pow(y - TownSpawn.Y, 2));
        var levelEst = Math.Clamp((int)(dist * 0.42), 1, 95);
        return Math.Clamp(((levelEst - 1) / 10) * 10 + 1, 1, 91);
    }

    public string GetRegionNameAt(int x, int y)
    {
        foreach (var c in Cities)
        {
            if (x >= c.MinX && x <= c.MaxX && y >= c.MinY && y <= c.MaxY)
                return c.Name;
        }
        return GetBiomeLabelPtBr(GetBiome(x, y));
    }

    public (int MinLevel, int MaxLevel) GetRecommendedLevelRange(int x, int y, BiomeType biome)
    {
        var dist = Math.Sqrt(Math.Pow(x - TownSpawn.X, 2) + Math.Pow(y - TownSpawn.Y, 2));
        var distBonus = Math.Clamp((int)(dist / 6.5), 0, 55);

        var (baseMin, baseMax) = biome switch
        {
            BiomeType.Plains => (1, 6),
            BiomeType.CherryBlossom => (4, 12),
            BiomeType.Forest => (6, 15),
            BiomeType.MushroomGrove => (10, 20),
            BiomeType.Swamp => (14, 25),
            BiomeType.Savanna => (18, 30),
            BiomeType.Jungle => (22, 35),
            BiomeType.Desert => (24, 38),
            BiomeType.CursedGraveyard => (30, 45),
            BiomeType.Tundra => (35, 50),
            BiomeType.FrozenPeaks => (42, 58),
            BiomeType.CrystalCavern => (46, 62),
            BiomeType.Volcano => (48, 65),
            BiomeType.Ashlands => (55, 72),
            BiomeType.ArcaneRuins => (62, 78),
            BiomeType.CorruptedAbyss => (76, 95),
            BiomeType.PvpFrontier => (50, 98),
            _ => (1, 6)
        };

        // Fora do continente inicial (dist > 140), escala gradualmente até o endgame (Nv. 100)
        var extra = dist > 140 ? Math.Min(40, (int)((dist - 140) / 8.0)) : 0;
        var minLv = Math.Clamp(Math.Max(baseMin, (distBonus / 2) + extra), 1, 95);
        var maxLv = Math.Clamp(Math.Max(baseMax + extra, minLv + 8), minLv + 2, 100);
        return (minLv, maxLv);
    }

    public GridPos FindRandomWalkableInWildPve(Random rng)
    {
        for (var tries = 0; tries < 300; tries++)
        {
            var x = rng.Next(-60, Width + 80);
            var y = rng.Next(-60, Height + 60);
            if (IsWalkable(x, y) && GetZoneType(x, y) == ZoneType.WildPve && GetTile(x, y) != TileType.DungeonPortal)
                return new GridPos(x, y);
        }

        return new GridPos(28, Height / 2);
    }

    public GridPos FindRandomWalkableInBiome(BiomeType targetBiome, Random rng)
    {
        // Procura primeiro numa área ampla ao redor do continente inicial (para garantir todos os 17 biomas!)
        for (var tries = 0; tries < 500; tries++)
        {
            var x = rng.Next(-160, Width + 200);
            var y = rng.Next(-180, Height + 180);
            if (GetBiome(x, y) == targetBiome && IsWalkable(x, y) && GetTile(x, y) != TileType.DungeonPortal)
                return new GridPos(x, y);
        }

        return FindRandomWalkableInWildPve(rng);
    }

    public GridPos? FindRandomWalkableNear(int centerX, int centerY, int minDist, int maxDist, Random rng)
    {
        for (var tries = 0; tries < 60; tries++)
        {
            var angle = rng.NextDouble() * Math.PI * 2.0;
            var dist = minDist + rng.NextDouble() * Math.Max(1, maxDist - minDist);
            var wx = centerX + (int)Math.Round(Math.Cos(angle) * dist);
            var wy = centerY + (int)Math.Round(Math.Sin(angle) * dist);
            if (IsWalkable(wx, wy) && GetZoneType(wx, wy) != ZoneType.SafeTown && GetTile(wx, wy) != TileType.DungeonPortal)
                return new GridPos(wx, wy);
        }

        return null;
    }

    public string[] ToTileRows()
    {
        var rows = new string[Height];
        for (var y = 0; y < Height; y++)
        {
            var chars = new char[Width];
            for (var x = 0; x < Width; x++)
            {
                chars[x] = TileGlyphs.ToChar(GetTile(x, y));
            }
            rows[y] = new string(chars);
        }

        return rows;
    }

    private WorldChunk GetOrCreateChunk(int cx, int cy) =>
        _chunks.GetOrAdd((cx, cy), static (key, self) => self.GenerateChunk(key.Cx, key.Cy), this);

    private WorldChunk GenerateChunk(int cx, int cy)
    {
        var chunk = new WorldChunk { ChunkX = cx, ChunkY = cy };
        var startX = cx * ChunkSize;
        var startY = cy * ChunkSize;
        var midY = Height / 2;

        // 1. Classificação de biomas grandes + terreno orgânico + rios suaves
        for (var ly = 0; ly < ChunkSize; ly++)
        {
            var wy = startY + ly;
            for (var lx = 0; lx < ChunkSize; lx++)
            {
                var wx = startX + lx;
                var biome = ComputeBiomeAt(wx, wy);
                chunk.Biomes[lx, ly] = biome;
                chunk.Tiles[lx, ly] = ComputeTerrainTile(wx, wy, biome);
            }
        }

        // 2. Estradas Reais e Pontes (eixo Leste-Oeste infinito em y=midY e 3 eixos Norte-Sul nas cidades!)
        for (var ly = 0; ly < ChunkSize; ly++)
        {
            var wy = startY + ly;
            for (var lx = 0; lx < ChunkSize; lx++)
            {
                var wx = startX + lx;
                var isHighway =
                    wy == midY ||
                    (wx == TownSpawn.X && Math.Abs(wy - midY) <= 220) ||
                    (wx == CentralCitySpawn.X && Math.Abs(wy - midY) <= 220) ||
                    (wx == EasternCitySpawn.X && Math.Abs(wy - midY) <= 220);

                if (isHighway && chunk.Biomes[lx, ly] != BiomeType.Town)
                {
                    chunk.Tiles[lx, ly] = chunk.Tiles[lx, ly] is TileType.Water or TileType.Lava
                        ? TileType.Bridge
                        : TileType.Road;
                }
            }
        }

        // 3. Cidades Seguras centrais (com 4 portões abertos — incluindo Portão Oeste para explorar X < 0!)
        foreach (var city in Cities)
        {
            if (startX + ChunkSize - 1 < city.MinX || startX > city.MaxX ||
                startY + ChunkSize - 1 < city.MinY || startY > city.MaxY)
                continue;

            var minX = Math.Max(startX, city.MinX);
            var maxX = Math.Min(startX + ChunkSize - 1, city.MaxX);
            var minY = Math.Max(startY, city.MinY);
            var maxY = Math.Min(startY + ChunkSize - 1, city.MaxY);

            for (var wy = minY; wy <= maxY; wy++)
            {
                for (var wx = minX; wx <= maxX; wx++)
                {
                    var lx = wx - startX;
                    var ly = wy - startY;
                    chunk.Biomes[lx, ly] = BiomeType.Town;

                    var isBorder = wx == city.MinX || wx == city.MaxX || wy == city.MinY || wy == city.MaxY;
                    var isEastGate = wx == city.MaxX && Math.Abs(wy - city.Spawn.Y) <= 1;
                    var isWestGate = wx == city.MinX && Math.Abs(wy - city.Spawn.Y) <= 1;
                    var isNorthGate = wy == city.MinY && Math.Abs(wx - city.Spawn.X) <= 1;
                    var isSouthGate = wy == city.MaxY && Math.Abs(wx - city.Spawn.X) <= 1;

                    chunk.Tiles[lx, ly] = (isBorder && !isEastGate && !isWestGate && !isNorthGate && !isSouthGate)
                        ? TileType.StoneWall
                        : TileType.TownFloor;
                }
            }
        }

        // 4. Portais de Masmorra determinísticos (1 portal a cada super-região de 2×2 chunks fora das cidades)
        if (FloorMod(cx, 2) == 0 && FloorMod(cy, 2) == 0)
        {
            var portalHash = HashNoise(cx * 17 + 3, cy * 31 + 11, Seed ^ 0x6A09);
            if (portalHash > 0.42)
            {
                var px = startX + 8 + (int)(HashNoise(cx, cy, Seed ^ 0x1111) * 16);
                var py = startY + 8 + (int)(HashNoise(cx, cy, Seed ^ 0x2222) * 16);
                var lx = px - startX;
                var ly = py - startY;
                if (chunk.Biomes[lx, ly] != BiomeType.Town)
                {
                    chunk.Tiles[lx, ly] = TileType.DungeonPortal;
                    var bracket = GetDungeonBracketForPortal(px, py);
                    _portalBrackets[new GridPos(px, py)] = bracket;
                    // Garante acesso caminhável ao redor do portal
                    if (lx > 0) chunk.Tiles[lx - 1, ly] = TileType.Road;
                    if (lx < ChunkSize - 1) chunk.Tiles[lx + 1, ly] = TileType.Road;
                    if (ly > 0) chunk.Tiles[lx, ly - 1] = TileType.Road;
                    if (ly < ChunkSize - 1) chunk.Tiles[lx, ly + 1] = TileType.Road;
                }
            }
        }

        return chunk;
    }

    private BiomeType ComputeBiomeAt(int x, int y)
    {
        // Preserva as 3 Cidades Seguras centrais
        foreach (var city in Cities)
        {
            if (x >= city.MinX && x <= city.MaxX && y >= city.MinY && y <= city.MaxY)
                return BiomeType.Town;
        }

        // Preserva a área clássica da Fronteira PvP próxima a PvpZoneSamplePos (compatível com testes e jogadores antigos)
        if (x >= Width - 22 && x <= Width + 18 && y >= 14 && y <= Height - 14)
            return BiomeType.PvpFrontier;

        var distFromTown = Math.Sqrt(Math.Pow(x - TownSpawn.X, 2) + Math.Pow(y - TownSpawn.Y, 2));

        // Biomas MUITO GRANDES (~105–130 tiles de escala!) usando Value Noise 2D suave multi-oitava
        var temp = FbmNoise(x, y, scale: 122.0, Seed ^ 0x13579BDF);
        var hum = FbmNoise(x, y, scale: 112.0, Seed ^ 0x2468ACE1);
        var weird = FbmNoise(x, y, scale: 130.0, Seed ^ 0x55AA33CC);

        // Cinturão inicial seguro/suave ao redor da Vila de Slopia (dist < 42)
        if (distFromTown < 42.0)
        {
            if (hum > 0.60) return BiomeType.Forest;
            if (temp > 0.56) return BiomeType.CherryBlossom;
            return BiomeType.Plains;
        }

        // Zonas PvP Abertas raras em regiões distantes de alta anomalia
        if (distFromTown > 150.0 && weird > 0.84 && temp > 0.45 && temp < 0.72)
            return BiomeType.PvpFrontier;

        // 17 Biomas Selvagens ricos e orgânicos!
        if (temp < 0.30)
        {
            if (weird > 0.66) return BiomeType.CrystalCavern;
            if (hum > 0.54) return BiomeType.FrozenPeaks;
            return BiomeType.Tundra;
        }

        if (temp < 0.64)
        {
            if (weird > 0.72) return BiomeType.ArcaneRuins;
            if (weird < 0.25) return BiomeType.CursedGraveyard;
            if (hum > 0.70) return BiomeType.Swamp;
            if (hum > 0.56) return BiomeType.MushroomGrove;
            if (hum > 0.41) return BiomeType.Forest;
            if (hum > 0.27) return BiomeType.CherryBlossom;
            return BiomeType.Plains;
        }

        // Regiões quentes / vulcânicas / abissais (temp >= 0.64)
        if (weird > 0.72) return BiomeType.CorruptedAbyss;
        if (weird < 0.24 && temp > 0.73) return BiomeType.Volcano;
        if (weird < 0.34) return BiomeType.Ashlands;
        if (hum > 0.60) return BiomeType.Jungle;
        if (hum > 0.38) return BiomeType.Savanna;
        return BiomeType.Desert;
    }

    private TileType ComputeTerrainTile(int x, int y, BiomeType biome)
    {
        var noise = HashNoise(x, y, Seed);
        var detail = HashNoise(x * 3 + 7, y * 5 + 13, Seed ^ 0x5A5A);
        var river = FbmNoise(x, y, scale: 52.0, Seed ^ 0x77771234);
        var isRiver = Math.Abs(river - 0.50) < 0.024;

        if (isRiver)
        {
            return biome is BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss
                ? TileType.Lava
                : TileType.Water;
        }

        return biome switch
        {
            BiomeType.Plains => noise > 0.92 ? TileType.Tree : TileType.Grass,
            BiomeType.Forest => noise > 0.78 ? TileType.Tree : TileType.Grass,
            BiomeType.CherryBlossom => noise > 0.84 ? TileType.Tree : TileType.CherryGround,
            BiomeType.MushroomGrove => noise > 0.86 ? TileType.Crystal : (detail > 0.89 ? TileType.Water : TileType.MushroomFloor),
            BiomeType.Swamp => noise > 0.86 ? TileType.Water : (detail > 0.90 ? TileType.Tree : TileType.Swamp),
            BiomeType.Savanna => noise > 0.91 ? TileType.Tree : (detail > 0.93 ? TileType.Mountain : TileType.SavannaGrass),
            BiomeType.Jungle => noise > 0.76 ? TileType.Tree : (detail > 0.92 ? TileType.Water : TileType.JungleFloor),
            BiomeType.Desert => noise > 0.89 ? TileType.Mountain : TileType.Sand,
            BiomeType.CursedGraveyard => noise > 0.88 ? TileType.StoneWall : (detail > 0.91 ? TileType.Tree : TileType.GraveyardSoil),
            BiomeType.Tundra => noise > 0.88 ? TileType.Mountain : (detail > 0.89 ? TileType.Tree : TileType.Snow),
            BiomeType.FrozenPeaks => noise > 0.82 ? TileType.Mountain : (detail > 0.89 ? TileType.Crystal : TileType.Snow),
            BiomeType.CrystalCavern => noise > 0.84 ? TileType.Crystal : (detail > 0.90 ? TileType.Mountain : TileType.RuinsFloor),
            BiomeType.Volcano => noise > 0.86 ? TileType.Mountain : (detail > 0.85 ? TileType.Lava : TileType.AshGround),
            BiomeType.Ashlands => noise > 0.88 ? TileType.Mountain : (detail > 0.89 ? TileType.Lava : TileType.AshGround),
            BiomeType.ArcaneRuins => noise > 0.87 ? TileType.Crystal : (detail > 0.86 ? TileType.StoneWall : TileType.RuinsFloor),
            BiomeType.CorruptedAbyss => noise > 0.88 ? TileType.Crystal : (detail > 0.84 ? TileType.Lava : TileType.AbyssGround),
            BiomeType.PvpFrontier => noise > 0.89 ? TileType.Mountain : (detail > 0.86 ? TileType.Crystal : TileType.PvpGround),
            _ => TileType.Grass
        };
    }

    private static double FbmNoise(int x, int y, double scale, int seed)
    {
        var n1 = SmoothValueNoise(x / scale, y / scale, seed);
        var n2 = SmoothValueNoise(x / (scale * 0.45), y / (scale * 0.45), seed ^ 0x3C6EF372);
        return (n1 * 0.72) + (n2 * 0.28);
    }

    private static double SmoothValueNoise(double x, double y, int seed)
    {
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        // Smoothstep cúbico para transições naturais entre biomas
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
