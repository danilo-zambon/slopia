using Slopia.Core.Models;

namespace Slopia.Server.World;

public sealed record CityHubInfo(string Id, string Name, GridPos Spawn, int MinX, int MaxX, int MinY, int MaxY);

/// <summary>
/// Gerador procedural determinístico (via Seed) do Continente expandido de Slopia (180×104):
/// - 3 Cidades Seguras: Vila de Slopia (Oeste), Bastilha do Sol (Centro) e Cidadela Astral (Leste)
/// - 9 Regiões Selvagens/PvP com faixas progressivas de poder (Nv. 1–6 até Nv. 76–100)
/// - Estradas Reais, Pontes sobre lagos/lava e 6 Portais de Masmorra espalhados pelo continente
/// </summary>
public sealed class ProceduralMapGenerator
{
    public string ZoneName { get; } = "Continente de Slopia";
    public int Width { get; }
    public int Height { get; }
    public int Seed { get; }
    public GridPos TownSpawn { get; }
    public GridPos CentralCitySpawn { get; }
    public GridPos EasternCitySpawn { get; }
    public GridPos PvpZoneSamplePos { get; }
    public IReadOnlyList<CityHubInfo> Cities { get; }

    private readonly TileType[,] _tiles;
    private readonly BiomeType[,] _biomes;
    private readonly Dictionary<GridPos, int> _portalBrackets = new();

    public ProceduralMapGenerator(int seed = 1337, int width = 180, int height = 104)
    {
        Seed = seed;
        Width = width;
        Height = height;
        _tiles = new TileType[width, height];
        _biomes = new BiomeType[width, height];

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

        Generate();
    }

    private void Generate()
    {
        var rng = new Random(Seed);
        var midY = Height / 2;
        var pvpStartX = Width - 22;

        // 1. Classifica biomas e terreno base por regiões geográficas com progressão Oeste -> Leste
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (x == 0 || y == 0 || x == Width - 1 || y == Height - 1)
                {
                    _tiles[x, y] = TileType.StoneWall;
                    _biomes[x, y] = BiomeType.Plains;
                    continue;
                }

                var noise = HashNoise(x, y, Seed);
                var detail = HashNoise(x * 3 + 7, y * 5 + 13, Seed ^ 0x5A5A);

                if (x >= pvpStartX)
                {
                    _biomes[x, y] = BiomeType.PvpFrontier;
                    _tiles[x, y] = noise > 0.89 ? TileType.Mountain : (noise > 0.84 ? TileType.Crystal : TileType.PvpGround);
                }
                else if (x >= 118 && y < midY - 14)
                {
                    _biomes[x, y] = BiomeType.ArcaneRuins;
                    _tiles[x, y] = noise > 0.87 ? TileType.Crystal : (noise > 0.80 ? TileType.StoneWall : TileType.RuinsFloor);
                }
                else if (x >= 118 && y > midY + 14)
                {
                    _biomes[x, y] = BiomeType.CorruptedAbyss;
                    _tiles[x, y] = noise > 0.88 ? TileType.Crystal : (noise > 0.82 ? TileType.Lava : TileType.AbyssGround);
                }
                else if (x >= 118)
                {
                    _biomes[x, y] = BiomeType.Volcano;
                    _tiles[x, y] = noise > 0.86 ? TileType.Mountain : (detail > 0.86 ? TileType.Lava : TileType.PvpGround);
                }
                else if (x >= 62 && y < midY - 8)
                {
                    _biomes[x, y] = BiomeType.Tundra;
                    _tiles[x, y] = noise > 0.86 ? TileType.Mountain : (detail > 0.88 ? TileType.Tree : TileType.Snow);
                }
                else if (x >= 62 && y > midY + 8)
                {
                    _biomes[x, y] = BiomeType.Desert;
                    _tiles[x, y] = noise > 0.87 ? TileType.Mountain : TileType.Sand;
                }
                else if (x >= 22 && y < midY - 14)
                {
                    _biomes[x, y] = BiomeType.Forest;
                    _tiles[x, y] = noise > 0.76 ? TileType.Tree : TileType.Grass;
                }
                else if (x >= 22 && y > midY + 14)
                {
                    _biomes[x, y] = BiomeType.Swamp;
                    _tiles[x, y] = noise > 0.86 ? TileType.Water : TileType.Swamp;
                }
                else
                {
                    _biomes[x, y] = BiomeType.Plains;
                    _tiles[x, y] = noise > 0.91 ? TileType.Tree : TileType.Grass;
                }
            }
        }

        // 2. Lagos e rios naturais nas Planícies, Floresta e Tundra + poças de Lava no Vulcão
        for (var p = 0; p < 10; p++)
        {
            var cx = rng.Next(26, Width - 28);
            var cy = rng.Next(8, Height - 8);
            if (Math.Abs(cy - midY) <= 5)
                continue;

            var liquid = _biomes[cx, cy] is BiomeType.Volcano or BiomeType.CorruptedAbyss ? TileType.Lava : TileType.Water;
            for (var dy = -2; dy <= 2; dy++)
            {
                for (var dx = -3; dx <= 3; dx++)
                {
                    var wx = cx + dx;
                    var wy = cy + dy;
                    if (wx > 22 && wx < Width - 24 && wy > 3 && wy < Height - 3 && Math.Abs(dx) + Math.Abs(dy) <= 3)
                    {
                        _tiles[wx, wy] = liquid;
                    }
                }
            }
        }

        // 3. Constrói as 3 Cidades Seguras com muralhas e 4 portões abertos!
        foreach (var city in Cities)
        {
            CarveCityHub(city);
        }

        // 4. Estradas Reais + Pontes conectando todas as Cidades e Regiões!
        // Rodovia principal Oeste -> Leste (Vila de Slopia -> Bastilha do Sol -> Cidadela Astral -> Fronteira PvP)
        for (var x = 19; x < Width - 2; x++)
        {
            if (_biomes[x, midY] != BiomeType.Town)
                LayRoadOrBridge(x, midY);
        }

        // Eixo Norte-Sul Oeste (Floresta <-> Planícies <-> Pântano)
        for (var y = 6; y <= Height - 7; y++)
            LayRoadOrBridge(42, y);

        // Eixo Norte-Sul Central (Tundra <-> Bastilha do Sol <-> Deserto)
        for (var y = 6; y <= Height - 7; y++)
        {
            if (_biomes[CentralCitySpawn.X, y] != BiomeType.Town)
                LayRoadOrBridge(CentralCitySpawn.X, y);
        }

        // Eixo Norte-Sul Leste (Ruínas Arcanas <-> Cidadela Astral <-> Abismo Corrompido)
        for (var y = 6; y <= Height - 7; y++)
        {
            if (_biomes[EasternCitySpawn.X, y] != BiomeType.Town)
                LayRoadOrBridge(EasternCitySpawn.X, y);
        }

        // 5. Portais de Masmorra espalhados por cada faixa de nível do continente!
        PlacePortal(42, 8, levelBracket: 1);             // Floresta (Lv 1-10)
        PlacePortal(42, Height - 9, levelBracket: 11);   // Pântano (Lv 11-20)
        PlacePortal(CentralCitySpawn.X, Height - 9, levelBracket: 21); // Deserto (Lv 21-30)
        PlacePortal(CentralCitySpawn.X, 8, levelBracket: 41);          // Tundra (Lv 41-50)
        PlacePortal(EasternCitySpawn.X, 8, levelBracket: 61);          // Ruínas Arcanas (Lv 61-70)
        PlacePortal(EasternCitySpawn.X, Height - 9, levelBracket: 81); // Abismo Corrompido (Lv 81-90)
    }

    private void CarveCityHub(CityHubInfo city)
    {
        var cx = city.Spawn.X;
        var cy = city.Spawn.Y;
        for (var y = city.MinY; y <= city.MaxY; y++)
        {
            for (var x = city.MinX; x <= city.MaxX; x++)
            {
                _biomes[x, y] = BiomeType.Town;
                var isBorder = x == city.MinX || x == city.MaxX || y == city.MinY || y == city.MaxY;
                var isEastGate = x == city.MaxX && Math.Abs(y - cy) <= 1;
                var isWestGate = x == city.MinX && Math.Abs(y - cy) <= 1 && city.Id != "vila_slopia";
                var isNorthGate = y == city.MinY && Math.Abs(x - cx) <= 1;
                var isSouthGate = y == city.MaxY && Math.Abs(x - cx) <= 1;

                _tiles[x, y] = (isBorder && !isEastGate && !isWestGate && !isNorthGate && !isSouthGate)
                    ? TileType.StoneWall
                    : TileType.TownFloor;
            }
        }
    }

    private void LayRoadOrBridge(int x, int y)
    {
        if (x <= 1 || y <= 1 || x >= Width - 1 || y >= Height - 1)
            return;

        _tiles[x, y] = _tiles[x, y] is TileType.Water or TileType.Lava
            ? TileType.Bridge
            : TileType.Road;
    }

    private void PlacePortal(int x, int y, int levelBracket)
    {
        if (x <= 1 || y <= 1 || x >= Width - 1 || y >= Height - 1)
            return;

        _tiles[x, y] = TileType.DungeonPortal;
        _portalBrackets[new GridPos(x, y)] = levelBracket;
        if (y + 1 < Height - 1) _tiles[x, y + 1] = TileType.Road;
        if (x - 1 > 1) _tiles[x - 1, y] = TileType.Road;
        if (x + 1 < Width - 1) _tiles[x + 1, y] = TileType.Road;
    }

    public int GetDungeonBracketForPortal(int x, int y)
    {
        if (_portalBrackets.TryGetValue(new GridPos(x, y), out var bracket))
            return bracket;
        return x >= 118 ? 61 : (x >= 62 ? 21 : (y < Height / 2 ? 1 : 11));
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

    public TileType GetTile(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
            return TileType.StoneWall;
        return _tiles[x, y];
    }

    public BiomeType GetBiome(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
            return BiomeType.Plains;
        return _biomes[x, y];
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

    public GridPos FindRandomWalkableInWildPve(Random rng)
    {
        for (var tries = 0; tries < 300; tries++)
        {
            var x = rng.Next(22, Width - 23);
            var y = rng.Next(3, Height - 3);
            if (IsWalkable(x, y) && GetZoneType(x, y) == ZoneType.WildPve && GetTile(x, y) != TileType.DungeonPortal)
                return new GridPos(x, y);
        }

        return new GridPos(28, Height / 2);
    }

    public GridPos FindRandomWalkableInBiome(BiomeType targetBiome, Random rng)
    {
        for (var tries = 0; tries < 350; tries++)
        {
            var x = rng.Next(22, Width - 4);
            var y = rng.Next(3, Height - 3);
            if (GetBiome(x, y) == targetBiome && IsWalkable(x, y) && GetTile(x, y) != TileType.DungeonPortal)
                return new GridPos(x, y);
        }

        return FindRandomWalkableInWildPve(rng);
    }

    public string[] ToTileRows()
    {
        var rows = new string[Height];
        for (var y = 0; y < Height; y++)
        {
            var chars = new char[Width];
            for (var x = 0; x < Width; x++)
            {
                chars[x] = TileGlyphs.ToChar(_tiles[x, y]);
            }
            rows[y] = new string(chars);
        }

        return rows;
    }

    public static string GetBiomeLabelPtBr(BiomeType biome) => biome switch
    {
        BiomeType.Town => "Cidade Segura",
        BiomeType.Plains => "Planicies Verdes (Nv. 1-6)",
        BiomeType.Forest => "Floresta Ancestral (Nv. 6-15)",
        BiomeType.Swamp => "Pantano Sombrio (Nv. 14-25)",
        BiomeType.Desert => "Deserto Escaldante (Nv. 24-38)",
        BiomeType.Tundra => "Tundra Glacial (Nv. 35-50)",
        BiomeType.Volcano => "Montanhas Vulcanicas (Nv. 48-65)",
        BiomeType.ArcaneRuins => "Ruinas Arcanas (Nv. 62-78)",
        BiomeType.CorruptedAbyss => "Abismo Corrompido (Nv. 76-95)",
        BiomeType.PvpFrontier => "Fronteira PvP Aberta (Nv. 50-100)",
        _ => "Terras de Slopia"
    };
}
