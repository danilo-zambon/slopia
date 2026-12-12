using Slopia.Core.Models;

namespace Slopia.Server.World;

/// <summary>
/// Gerador procedural determinístico (via Seed) do Overworld multi-bioma da Fase 2 (96x54):
/// - Vila Segura de Slopia (Oeste)
/// - Planícies Verdes (Centro-Oeste, Lv 1-3)
/// - Floresta Densa (Norte, Lv 3-6) + Portal de Masmorra
/// - Pântano Sombrio (Sul, Lv 5-9) + Portal de Masmorra
/// - Deserto Árido (Centro-Leste, Lv 8-12) + Portal de Masmorra
/// - Fronteira PvP Aberta (Extremo Leste, x >= 76)
/// </summary>
public sealed class ProceduralMapGenerator
{
    public string ZoneName { get; } = "Continente de Slopia";
    public int Width { get; }
    public int Height { get; }
    public int Seed { get; }
    public GridPos TownSpawn { get; }

    private readonly TileType[,] _tiles;
    private readonly BiomeType[,] _biomes;

    public ProceduralMapGenerator(int seed = 1337, int width = 96, int height = 54)
    {
        Seed = seed;
        Width = width;
        Height = height;
        _tiles = new TileType[width, height];
        _biomes = new BiomeType[width, height];
        TownSpawn = new GridPos(9, height / 2);

        Generate();
    }

    private void Generate()
    {
        var rng = new Random(Seed);
        var midY = Height / 2;

        // 1. Classifica biomas e terreno base via coordenadas + variação procedural determinística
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

                if (x >= 76)
                {
                    _biomes[x, y] = BiomeType.PvpFrontier;
                    _tiles[x, y] = noise > 0.88 ? TileType.Mountain : TileType.PvpGround;
                }
                else if (x >= 54)
                {
                    _biomes[x, y] = BiomeType.Desert;
                    _tiles[x, y] = noise > 0.86 ? TileType.Mountain : TileType.Sand;
                }
                else if (x >= 20 && y < midY - 6)
                {
                    _biomes[x, y] = BiomeType.Forest;
                    _tiles[x, y] = noise > 0.74 ? TileType.Tree : TileType.Grass;
                }
                else if (x >= 20 && y > midY + 6)
                {
                    _biomes[x, y] = BiomeType.Swamp;
                    _tiles[x, y] = noise > 0.85 ? TileType.Water : TileType.Swamp;
                }
                else
                {
                    _biomes[x, y] = BiomeType.Plains;
                    _tiles[x, y] = noise > 0.90 ? TileType.Tree : TileType.Grass;
                }
            }
        }

        // 2. Lagos naturais nas Planícies/Floresta
        for (var p = 0; p < 4; p++)
        {
            var cx = rng.Next(22, 50);
            var cy = rng.Next(6, Height - 6);
            if (Math.Abs(cy - midY) <= 3)
                continue;

            for (var dy = -1; dy <= 1; dy++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    var wx = cx + dx;
                    var wy = cy + dy;
                    if (wx > 18 && wx < 52 && wy > 2 && wy < Height - 2 && Math.Abs(dx) + Math.Abs(dy) <= 2)
                    {
                        _tiles[wx, wy] = TileType.Water;
                    }
                }
            }
        }

        // 3. Vila Segura de Slopia (Oeste: x 3..16, y midY-7 .. midY+7)
        var townTop = Math.Max(2, midY - 7);
        var townBottom = Math.Min(Height - 3, midY + 7);
        for (var y = townTop; y <= townBottom; y++)
        {
            for (var x = 3; x <= 16; x++)
            {
                _biomes[x, y] = BiomeType.Town;
                var isBorder = x == 3 || x == 16 || y == townTop || y == townBottom;
                var isEastGate = x == 16 && Math.Abs(y - midY) <= 1;
                var isNorthGate = y == townTop && Math.Abs(x - 10) <= 1;
                var isSouthGate = y == townBottom && Math.Abs(x - 10) <= 1;

                _tiles[x, y] = (isBorder && !isEastGate && !isNorthGate && !isSouthGate)
                    ? TileType.StoneWall
                    : TileType.TownFloor;
            }
        }

        // 4. Estradas conectando Vila -> Planícies -> Deserto -> Fronteira PvP
        for (var x = 15; x < Width - 2; x++)
        {
            _tiles[x, midY] = TileType.Road;
        }

        // Bifurcação Norte (Floresta) e Sul (Pântano)
        for (var y = 8; y <= Height - 9; y++)
        {
            _tiles[34, y] = TileType.Road;
        }

        // 5. Três Portais de Masmorra (Floresta Lv 1-10, Pântano Lv 11-20, Deserto Lv 21-30)
        PlacePortal(34, 7);
        PlacePortal(34, Height - 8);
        PlacePortal(64, midY - 8);
    }

    private void PlacePortal(int x, int y)
    {
        if (x <= 1 || y <= 1 || x >= Width - 1 || y >= Height - 1)
            return;

        _tiles[x, y] = TileType.DungeonPortal;
        if (y + 1 < Height - 1) _tiles[x, y + 1] = TileType.Road;
        if (x - 1 > 1) _tiles[x - 1, y] = TileType.Road;
        if (x + 1 < Width - 1) _tiles[x + 1, y] = TileType.Road;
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
        for (var tries = 0; tries < 250; tries++)
        {
            var x = rng.Next(19, 74);
            var y = rng.Next(2, Height - 2);
            if (IsWalkable(x, y) && GetZoneType(x, y) == ZoneType.WildPve && GetTile(x, y) != TileType.DungeonPortal)
                return new GridPos(x, y);
        }

        return new GridPos(24, Height / 2);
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
        BiomeType.Town => "Vila de Slopia",
        BiomeType.Plains => "Planicies Verdes (Lv 1-3)",
        BiomeType.Forest => "Floresta Densa (Lv 3-6)",
        BiomeType.Swamp => "Pantano Sombrio (Lv 5-9)",
        BiomeType.Desert => "Deserto Arido (Lv 8-12)",
        BiomeType.PvpFrontier => "Fronteira PvP Aberta",
        _ => "Terras de Slopia"
    };
}
