using Slopia.Core.Models;

namespace Slopia.Server.World;

/// <summary>
/// Gerador procedural determinístico (via Seed) do mapa inicial da Fase 1:
/// - Oeste: Vila Segura de Slopia (SafeTown)
/// - Centro: Terras Selvagens PvE (WildPve) com floresta, lagos e portal de masmorra
/// - Leste: Fronteira PvP Aberta (OpenPvp)
/// </summary>
public sealed class ProceduralMapGenerator
{
    public string ZoneName { get; } = "Planícies de Slopia";
    public int Width { get; }
    public int Height { get; }
    public int Seed { get; }
    public GridPos TownSpawn { get; }

    private readonly TileType[,] _tiles;

    public ProceduralMapGenerator(int seed = 1337, int width = 64, int height = 34)
    {
        Seed = seed;
        Width = width;
        Height = height;
        _tiles = new TileType[width, height];
        TownSpawn = new GridPos(9, height / 2);

        Generate();
    }

    private void Generate()
    {
        var rng = new Random(Seed);

        // 1. Terreno base + borda de muralha de pedra
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (x == 0 || y == 0 || x == Width - 1 || y == Height - 1)
                {
                    _tiles[x, y] = TileType.StoneWall;
                    continue;
                }

                if (x >= 48)
                {
                    _tiles[x, y] = TileType.PvpGround;
                }
                else
                {
                    _tiles[x, y] = TileType.Grass;
                }
            }
        }

        // 2. Obstáculos procedurais nas áreas selvagens e PvP (árvores e pequenos lagos)
        for (var i = 0; i < 95; i++)
        {
            var tx = rng.Next(18, Width - 2);
            var ty = rng.Next(2, Height - 2);
            if (Math.Abs(ty - (Height / 2)) <= 2)
                continue; // Mantém a estrada central livre

            _tiles[tx, ty] = TileType.Tree;
        }

        for (var p = 0; p < 3; p++)
        {
            var cx = rng.Next(22, 44);
            var cy = p % 2 == 0 ? rng.Next(4, 11) : rng.Next(Height - 10, Height - 4);
            for (var dy = -1; dy <= 1; dy++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    var wx = cx + dx;
                    var wy = cy + dy;
                    if (wx > 17 && wx < 47 && wy > 1 && wy < Height - 1 && (Math.Abs(dx) + Math.Abs(dy) <= 2))
                    {
                        _tiles[wx, wy] = TileType.Water;
                    }
                }
            }
        }

        // 3. Vila Segura de Slopia (x: 3..15, y: 10..24)
        var townTop = Math.Max(2, (Height / 2) - 6);
        var townBottom = Math.Min(Height - 3, (Height / 2) + 6);
        for (var y = townTop; y <= townBottom; y++)
        {
            for (var x = 3; x <= 15; x++)
            {
                var isBorder = x == 3 || x == 15 || y == townTop || y == townBottom;
                var isEastGate = x == 15 && Math.Abs(y - (Height / 2)) <= 1;

                if (isBorder && !isEastGate)
                    _tiles[x, y] = TileType.StoneWall;
                else
                    _tiles[x, y] = TileType.TownFloor;
            }
        }

        // 4. Estrada ligando a Vila às Terras Selvagens e à Fronteira PvP
        var roadY = Height / 2;
        for (var x = 14; x < Width - 2; x++)
        {
            _tiles[x, roadY] = TileType.Road;
        }

        // 5. Portal de Masmorra (prévia visual para Fases 2/5)
        var portalX = 36;
        var portalY = Math.Max(3, roadY - 6);
        _tiles[portalX, portalY] = TileType.DungeonPortal;
        _tiles[portalX, portalY + 1] = TileType.Road;
    }

    public TileType GetTile(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
            return TileType.StoneWall;
        return _tiles[x, y];
    }

    public bool IsWalkable(int x, int y) => TileGlyphs.IsWalkable(GetTile(x, y));

    public ZoneType GetZoneType(int x, int y)
    {
        if (x >= 3 && x <= 15 && Math.Abs(y - (Height / 2)) <= 6)
            return ZoneType.SafeTown;
        if (x >= 48)
            return ZoneType.OpenPvp;
        return ZoneType.WildPve;
    }

    public GridPos FindRandomWalkableInWildPve(Random rng)
    {
        for (var tries = 0; tries < 200; tries++)
        {
            var x = rng.Next(18, 46);
            var y = rng.Next(2, Height - 2);
            if (IsWalkable(x, y) && GetTile(x, y) != TileType.DungeonPortal)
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
}
