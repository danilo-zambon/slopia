using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Client.Sprites;
using Slopia.Client.Vfx;
using Slopia.Contracts;

namespace Slopia.Client.Graphics;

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
    private readonly Dictionary<(TerrainTileKind Terrain, int Phase), Texture2D> _terrainCache = [];
    private Texture2D? _horizontalStoneWallCache;
    private readonly Dictionary<(ushort OutfitId, int Dir, int Phase), Texture2D> _outfitCache = [];
    private readonly Dictionary<ushort, Texture2D> _itemCache = [];
    private readonly Dictionary<(ProceduralVfxArchetype Arch, int Seed, string C1, string C2, string C3, string Outline, byte Frames, float Scale, ProceduralVfxArchetype? Proj, ProceduralVfxArchetype? Imp, ProceduralVfxArchetype? Area), Texture2D> _vfxCache = [];

    public Texture2D WhitePixel => _whitePixel;

    public GpuSpriteCache(GraphicsDevice device)
    {
        _device = device;
        _pack = SpritePackLoader.Preferred;
        _whitePixel = new Texture2D(device, 1, 1);
        _whitePixel.SetData([Color.White]);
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
    /// Retorna a sprite de parede de pedra na orientação vertical (original) ou horizontal (rotacionada 90° em pixel-perfect).
    /// </summary>
    public Texture2D GetStoneWallTexture(bool horizontal)
    {
        var verticalTex = GetTerrainTexture(TerrainTileKind.StoneWall, 0);
        if (!horizontal)
            return verticalTex;

        if (_horizontalStoneWallCache is not null)
            return _horizontalStoneWallCache;

        _horizontalStoneWallCache = RotateTexture90Clockwise(verticalTex);
        return _horizontalStoneWallCache;
    }

    private Texture2D RotateTexture90Clockwise(Texture2D src)
    {
        var w = src.Width;
        var h = src.Height;
        var srcPixels = new Color[w * h];
        src.GetData(srcPixels);

        var rotW = h;
        var rotH = w;
        var dstPixels = new Color[rotW * rotH];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var dstX = h - 1 - y;
                var dstY = x;
                dstPixels[(dstY * rotW) + dstX] = srcPixels[(y * w) + x];
            }
        }

        var rotated = new Texture2D(_device, rotW, rotH);
        rotated.SetData(dstPixels);
        return rotated;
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
                TerrainTileKind.StoneWall => isFull ? [1450, 1294, 1050] : [1050, 1052, 159],
                TerrainTileKind.WoodFloor => isFull ? [408, 356] : [171, 159],
                TerrainTileKind.DungeonFloor => isFull ? [499, 410] : [165, 159],
                TerrainTileKind.StairsDown => isFull ? [4836, 429, 499] : [429, 165],
                TerrainTileKind.StairsUp => isFull ? [1958, 1385, 499] : [1385, 165],
                TerrainTileKind.Lava => isFull ? [728, 727] : [2261, 159],
                TerrainTileKind.TreeBlocked => isFull ? [3614, 3615, 2700] : [2584, 106],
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
        _horizontalStoneWallCache?.Dispose();
        foreach (var t in _outfitCache.Values) t.Dispose();
        foreach (var t in _itemCache.Values) t.Dispose();
        foreach (var t in _vfxCache.Values) t.Dispose();
        _whitePixel.Dispose();
    }
}
