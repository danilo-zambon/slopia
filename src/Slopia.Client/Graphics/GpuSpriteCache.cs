using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Client.Sprites;
using Slopia.Client.Vfx;
using Slopia.Contracts;

namespace Slopia.Client.Graphics;

public enum StoneWallPiece : byte
{
    Vertical = 0,
    Horizontal = 1,
    Corner = 2,
    Pillar = 3
}

public enum StairsVisualPiece : byte
{
    StoneDown = 0,
    WoodDown = 1,
    StoneUp = 2,
    WoodUp = 3
}

/// <summary>
/// Cache GPU de texturas:
/// - Terrenos, paredes, objetos e outfits 4-direcionais vêm exclusivamente de SpritePackLoader (PixelArt/ + data/sprites/);
/// - Efeitos visuais de skills vêm exclusivamente de ProceduralSkillVfxSynthesizer.
/// </summary>
public sealed class GpuSpriteCache : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly SpritePackLoader? _pack;
    private readonly Texture2D _whitePixel;
    private readonly Texture2D _circleFilled;
    private readonly Texture2D _circleRing;
    private readonly Dictionary<(TerrainTileKind Terrain, int Phase), Texture2D> _terrainCache = [];
    private readonly Dictionary<StoneWallPiece, Texture2D> _stoneWallCache = [];
    private readonly Dictionary<StairsVisualPiece, Texture2D> _stairsCache = [];
    private readonly Dictionary<(ushort OutfitId, int Dir, int Phase), Texture2D> _outfitCache = [];
    private readonly Dictionary<ushort, Texture2D> _itemCache = [];
    private readonly Dictionary<(ProceduralVfxArchetype Arch, int Seed, string C1, string C2, string C3, string Outline, byte Frames, float Scale, ProceduralVfxArchetype? Proj, ProceduralVfxArchetype? Imp, ProceduralVfxArchetype? Area), Texture2D> _vfxCache = [];

    public Texture2D WhitePixel => _whitePixel;
    public Texture2D CircleFilled => _circleFilled;
    public Texture2D CircleRing => _circleRing;

    public GpuSpriteCache(GraphicsDevice device)
    {
        _device = device;
        _pack = SpritePackLoader.Preferred;
        _whitePixel = new Texture2D(device, 1, 1);
        _whitePixel.SetData([Color.White]);
        _circleFilled = CreateCircleTexture(device, 64, ringOnly: false);
        _circleRing = CreateCircleTexture(device, 64, ringOnly: true);
    }

    private static Texture2D CreateCircleTexture(GraphicsDevice device, int size, bool ringOnly)
    {
        var pixels = new Color[size * size];
        var center = (size - 1) * 0.5f;
        var outerR = (size * 0.5f) - 1.0f;
        var innerR = outerR - 4.5f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x - center;
                var dy = y - center;
                var dist = MathF.Sqrt((dx * dx) + (dy * dy));
                var inside = ringOnly
                    ? (dist <= outerR && dist >= innerR)
                    : (dist <= outerR);
                if (inside)
                    pixels[(y * size) + x] = Color.White;
            }
        }
        var tex = new Texture2D(device, size, size);
        tex.SetData(pixels);
        return tex;
    }

    public Texture2D GetTerrainTexture(TerrainTileKind terrain, int animPhase = 0)
    {
        var key = (terrain, terrain is TerrainTileKind.Water or TerrainTileKind.Lava ? (animPhase & 3) : 0);
        if (_terrainCache.TryGetValue(key, out var cached))
            return cached;

        var tex = ComposeTerrainTexture(key.terrain, key.Item2);
        _terrainCache[key] = tex;
        return tex;
    }

    /// <summary>
    /// Resolve a peça nativa de parede 2.5D estilo Tibia a partir dos vizinhos cardinais.
    /// Na projeção oblíqua do Tibia, a parede vertical corre na borda Leste (Norte -> SE),
    /// a parede horizontal corre na borda Sul (Oeste -> SE), o canto une ambas em SE e o pilar fecha extremidades/isolados.
    /// </summary>
    public static StoneWallPiece ResolveStoneWallPiece(bool hasNorth, bool hasSouth, bool hasWest, bool hasEast)
    {
        if (hasNorth && hasWest)
            return StoneWallPiece.Corner;
        if (hasNorth)
            return StoneWallPiece.Vertical;
        if (hasWest)
            return StoneWallPiece.Horizontal;
        return StoneWallPiece.Pillar;
    }

    /// <summary>
    /// Escolhe o piso base sob uma parede de pedra coerente com o ambiente (templo, masmorra, madeira ou grama).
    /// </summary>
    public static TerrainTileKind ResolveWallBaseFloor(
        sbyte z,
        TerrainTileKind north,
        TerrainTileKind south,
        TerrainTileKind west,
        TerrainTileKind east)
    {
        TerrainTileKind[] neighbors = [north, south, west, east];
        foreach (var n in neighbors)
        {
            if (n is TerrainTileKind.TownStone or TerrainTileKind.DungeonFloor or TerrainTileKind.WoodFloor or TerrainTileKind.Road or TerrainTileKind.Sand)
                return n;
        }

        return z < 0
            ? TerrainTileKind.DungeonFloor
            : z > 0
                ? TerrainTileKind.WoodFloor
                : TerrainTileKind.Grass;
    }

    /// <summary>
    /// Retorna a sprite nativa de parede de pedra para cada peça (Vertical, Horizontal, Corner ou Pillar),
    /// sem rotação artificial que quebra a perspectiva 2.5D do Tibia.
    /// </summary>
    public Texture2D GetStoneWallTexture(StoneWallPiece piece)
    {
        if (_stoneWallCache.TryGetValue(piece, out var cached))
            return cached;

        Texture2D? tex = null;
        if (_pack is not null)
        {
            var isFull = _pack.ItemCount >= 10000;
            int[] candidates = piece switch
            {
                StoneWallPiece.Vertical => isFull ? [1450, 1294] : [935, 936],
                StoneWallPiece.Horizontal => isFull ? [1451, 1295] : [936, 935],
                StoneWallPiece.Corner => isFull ? [1454, 1298] : [944, 945, 935],
                StoneWallPiece.Pillar => isFull ? [1452, 1296] : [937, 935],
                _ => isFull ? [1452, 1296] : [937, 935]
            };

            foreach (var id in candidates)
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba))
                {
                    tex = RgbaBytesToTexture(rgba, w, h);
                    break;
                }
            }
        }

        tex ??= GetTerrainTexture(TerrainTileKind.StoneWall, 0);
        _stoneWallCache[piece] = tex;
        return tex;
    }

    /// <summary>
    /// Escolhe o piso base sob uma escada coerente com o andar e vizinhos (masmorra, madeira, templo, estrada ou grama).
    /// </summary>
    public static TerrainTileKind ResolveStairsBaseFloor(
        sbyte z,
        TerrainTileKind north,
        TerrainTileKind south,
        TerrainTileKind west,
        TerrainTileKind east) =>
        ResolveWallBaseFloor(z, north, south, west, east);

    /// <summary>
    /// Resolve a variante visual clássica de escada estilo Tibia (pedra ou madeira, subindo ou descendo).
    /// </summary>
    public static StairsVisualPiece ResolveStairsPiece(TerrainTileKind stairsTerrain, sbyte z, TerrainTileKind baseFloor)
    {
        var isWoodContext = z > 0 || baseFloor == TerrainTileKind.WoodFloor;
        if (stairsTerrain == TerrainTileKind.StairsDown)
            return isWoodContext ? StairsVisualPiece.WoodDown : StairsVisualPiece.StoneDown;

        return isWoodContext ? StairsVisualPiece.WoodUp : StairsVisualPiece.StoneUp;
    }

    /// <summary>
    /// Retorna os Client Item IDs nativos de escadas clássicas do Tibia (1x1 para descer, 2x2 para subir)
    /// tanto no pacote completo (tibia1000) quanto no fallback otsp.
    /// </summary>
    public static int[] GetStairsItemIdCandidates(StairsVisualPiece piece, bool isFullPack) => piece switch
    {
        StairsVisualPiece.StoneDown => isFullPack ? [428, 414, 412] : [997, 998, 995],
        StairsVisualPiece.WoodDown => isFullPack ? [412, 433, 428] : [997, 998, 995],
        StairsVisualPiece.StoneUp => isFullPack ? [1977, 1958, 1947] : [1005, 1006, 1009],
        StairsVisualPiece.WoodUp => isFullPack ? [5258, 1958, 1977] : [1005, 1006, 1009],
        _ => isFullPack ? [428, 414] : [997, 998]
    };

    public Texture2D GetStairsTexture(StairsVisualPiece piece)
    {
        if (_stairsCache.TryGetValue(piece, out var cached))
            return cached;

        Texture2D? tex = null;
        if (_pack is not null)
        {
            var isFull = _pack.ItemCount >= 10000;
            foreach (var id in GetStairsItemIdCandidates(piece, isFull))
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba))
                {
                    tex = RgbaBytesToTexture(rgba, w, h);
                    break;
                }
            }
        }

        tex ??= GetTerrainTexture(piece is StairsVisualPiece.StoneUp or StairsVisualPiece.WoodUp ? TerrainTileKind.StairsUp : TerrainTileKind.StairsDown, 0);
        _stairsCache[piece] = tex;
        return tex;
    }

    public Texture2D GetOutfitTexture(ushort requestedOutfitId, GridDirection facing, int walkPhase)
    {
        var tibiaDir = facing.ToCardinalFacing() switch
        {
            GridDirection.North => 0,
            GridDirection.East => 1,
            GridDirection.South => 2,
            GridDirection.West => 3,
            _ => 2
        };

        var key = (requestedOutfitId, tibiaDir, walkPhase & 3);
        if (_outfitCache.TryGetValue(key, out var cached))
            return cached;

        var tex = ComposeOutfitTexture(requestedOutfitId, tibiaDir, walkPhase & 3);
        _outfitCache[key] = tex;
        return tex;
    }

    public Texture2D GetItemTexture(ushort spriteItemId)
    {
        if (_itemCache.TryGetValue(spriteItemId, out var cached))
            return cached;

        Texture2D? tex = null;
        if (_pack is not null && spriteItemId > 0 && _pack.TryComposeItem(spriteItemId, out var w, out var h, out var rgba))
            tex = RgbaBytesToTexture(rgba, w, h);

        tex ??= CreateSolidFallback(32, 32, new Color(160, 140, 95));
        _itemCache[spriteItemId] = tex;
        return tex;
    }

    public Texture2D GetProceduralSkillVfxSheet(SkillVisualSpec spec)
    {
        var key = (
            spec.Archetype,
            spec.Seed,
            spec.PrimaryColorHex,
            spec.SecondaryColorHex,
            spec.AccentColorHex,
            spec.OutlineColorHex,
            spec.FrameCount,
            spec.Scale,
            spec.ProjectileArchetype,
            spec.ImpactArchetype,
            spec.AreaArchetype);
        if (_vfxCache.TryGetValue(key, out var cached))
            return cached;

        var sheet = ProceduralSkillVfxSynthesizer.SynthesizeSheet(spec);
        var tex = RgbaBytesToTexture(sheet.RgbaPixels, sheet.Width, sheet.Height);
        _vfxCache[key] = tex;
        return tex;
    }

    private Texture2D ComposeTerrainTexture(TerrainTileKind terrain, int phase)
    {
        if (_pack is not null)
        {
            var isFull = _pack.ItemCount >= 10000;
            int[] candidates = terrain switch
            {
                TerrainTileKind.Grass => [106, 102],
                TerrainTileKind.TownStone => isFull ? [870, 104, 159] : [159, 104],
                TerrainTileKind.Road => isFull ? [351, 152] : [152, 106],
                TerrainTileKind.Sand => isFull ? [231, 126] : [126, 106],
                TerrainTileKind.Water => isFull ? [622, 629] : [2260, 2261],
                TerrainTileKind.StoneWall => isFull ? [1450, 1294] : [935, 936, 159],
                TerrainTileKind.WoodFloor => isFull ? [408, 356] : [171, 159],
                TerrainTileKind.DungeonFloor => isFull ? [499, 410] : [165, 159],
                TerrainTileKind.StairsDown => GetStairsItemIdCandidates(StairsVisualPiece.StoneDown, isFull),
                TerrainTileKind.StairsUp => GetStairsItemIdCandidates(StairsVisualPiece.StoneUp, isFull),
                TerrainTileKind.Lava => isFull ? [728, 727] : [2261, 159],
                TerrainTileKind.TreeBlocked => isFull ? [3614, 3615, 2700] : [2584, 106],
                TerrainTileKind.TeleportPortal => isFull ? [1949, 1959] : [1122, 1121],
                TerrainTileKind.ShopCounter => isFull ? [2320, 2321, 2312] : [1104, 1189],
                _ => [106]
            };

            foreach (var id in candidates)
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba, phase))
                    return RgbaBytesToTexture(rgba, w, h);
            }
        }

        return CreateSolidFallback(32, 32, new Color(46, 94, 48));
    }

    private Texture2D ComposeOutfitTexture(ushort requestedId, int tibiaDir, int phase)
    {
        if (_pack is not null)
        {
            int[] candidates = [requestedId, (requestedId % Math.Max(1, _pack.OutfitCount)) + 1, 128, 27, 16, 1];
            foreach (var id in candidates)
            {
                if (_pack.TryComposeOutfit(id, tibiaDir, phase, out var w, out var h, out var rgba))
                    return RgbaBytesToTexture(rgba, w, h);
            }
        }

        return CreateSolidFallback(32, 32, new Color(220, 190, 90));
    }

    private Texture2D RgbaBytesToTexture(byte[] rgba, int width, int height)
    {
        var tex = new Texture2D(_device, width, height);
        tex.SetData(rgba);
        return tex;
    }

    private Texture2D CreateSolidFallback(int w, int h, Color c)
    {
        var tex = new Texture2D(_device, w, h);
        var arr = new Color[w * h];
        Array.Fill(arr, c);
        tex.SetData(arr);
        return tex;
    }

    public void Dispose()
    {
        foreach (var t in _terrainCache.Values) t.Dispose();
        foreach (var t in _stoneWallCache.Values) t.Dispose();
        foreach (var t in _stairsCache.Values) t.Dispose();
        foreach (var t in _outfitCache.Values) t.Dispose();
        foreach (var t in _itemCache.Values) t.Dispose();
        foreach (var t in _vfxCache.Values) t.Dispose();
        _circleFilled.Dispose();
        _circleRing.Dispose();
        _whitePixel.Dispose();
    }
}
