using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Client.Sprites;
using Slopia.Client.Vfx;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation.WorldGen;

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

public sealed record LoadedAnimeVfxSheet(
    string AssetId,
    Texture2D Texture,
    int FrameWidth,
    int FrameHeight,
    int FrameCount,
    int Fps,
    bool IsAdditive);

/// <summary>
/// Cache GPU de texturas:
/// - Terrenos, paredes, objetos e outfits 4-direcionais vêm de SpritePackLoader (PixelArt/ + data/sprites/);
/// - Efeitos visuais de skills usam sprite sheets 2D HD estilo anime em data/sprites/vfx/ (Nano Banana + HD 2D),
///   com fallback em ProceduralSkillVfxSynthesizer para ataques internos de monstros.
/// </summary>
public sealed class GpuSpriteCache : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly SpritePackLoader? _pack;
    private readonly Texture2D _whitePixel;
    private readonly Texture2D _circleFilled;
    private readonly Texture2D _circleRing;
    private readonly Texture2D _softRadialGlow;
    private readonly Dictionary<(TerrainTileKind Terrain, int Phase), Texture2D> _terrainCache = [];
    private readonly Dictionary<(TerrainTileKind Terrain, int Variant, int Phase), Texture2D> _groundVariantCache = [];
    private readonly Dictionary<(TerrainTileKind Invader, int Phase), Texture2D> _autotileSheetCache = [];
    private readonly Dictionary<(TilePropKind Prop, int Variant, int Phase), Texture2D> _propCache = [];
    private readonly Dictionary<int, Texture2D> _rawPackItemCache = [];
    private readonly Dictionary<StoneWallPiece, Texture2D> _stoneWallCache = [];
    private readonly Dictionary<(TilePropKind WallProp, StoneWallPiece Piece), Texture2D> _themedWallCache = [];
    private readonly Dictionary<(bool IsVolcanic, bool OpenE, bool OpenS), Texture2D> _mountainCliffCache = [];
    private readonly Dictionary<StairsVisualPiece, Texture2D> _stairsCache = [];
    private readonly Dictionary<(ushort OutfitId, int Dir, int Phase), Texture2D> _outfitCache = [];
    private readonly Dictionary<ushort, Texture2D> _itemCache = [];
    private readonly Dictionary<string, Texture2D?> _poraoRelicCache = new(StringComparer.Ordinal);
    private readonly Dictionary<(ProceduralVfxArchetype Arch, int Seed, string C1, string C2, string C3, string Outline, byte Frames, float Scale, ProceduralVfxArchetype? Proj, ProceduralVfxArchetype? Imp, ProceduralVfxArchetype? Area), Texture2D> _vfxCache = [];
    private readonly Dictionary<string, LoadedAnimeVfxSheet?> _animeVfxCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, VfxManifestAssetEntry> _vfxManifestById = new(StringComparer.Ordinal);
    private readonly Dictionary<ushort, HdCreatureArtEntry> _hdCreaturesByOutfit = [];
    private readonly Dictionary<ushort, string> _hdItemPathBySpriteId = [];
    private readonly Dictionary<string, string> _hdPropPathByKind = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _hdTerrainPathByKind = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _hdWallPathByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? _vfxDataRootDir;
    private readonly string? _repoRootDir;

    public Texture2D WhitePixel => _whitePixel;
    public Texture2D CircleFilled => _circleFilled;
    public Texture2D CircleRing => _circleRing;
    public Texture2D SoftRadialGlow => _softRadialGlow;

    public GpuSpriteCache(GraphicsDevice device)
    {
        _device = device;
        _pack = SpritePackLoader.Preferred;
        _whitePixel = new Texture2D(device, 1, 1);
        _whitePixel.SetData([Color.White]);
        _circleFilled = CreateCircleTexture(device, 64, ringOnly: false);
        _circleRing = CreateCircleTexture(device, 64, ringOnly: true);
        _softRadialGlow = CreateSoftRadialGlowTexture(device, 64);
        _vfxDataRootDir = ResolveVfxDirectory();
        _repoRootDir = _vfxDataRootDir is not null
            ? Directory.GetParent(Directory.GetParent(Directory.GetParent(_vfxDataRootDir)!.FullName)!.FullName)?.FullName
            : null;
        LoadVfxManifestMetadata();
        LoadHdArtManifestMetadata();
    }

    public int RegisteredAnimeVfxCount => _vfxManifestById.Count;
    public int RegisteredHdCreatureCount => _hdCreaturesByOutfit.Count;

    private void LoadHdArtManifestMetadata()
    {
        if (string.IsNullOrWhiteSpace(_repoRootDir))
            return;
        var path = Path.Combine(_repoRootDir, "data", "sprites", "hd_art_manifest.json");
        if (!File.Exists(path))
            return;
        try
        {
            var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var doc = JsonSerializer.Deserialize<HdArtManifestDocument>(File.ReadAllText(path), opts);
            if (doc is null) return;

            if (doc.Creatures is not null)
            {
                foreach (var c in doc.Creatures)
                {
                    if (c.OutfitId >= 9001)
                        _hdCreaturesByOutfit[c.OutfitId] = c;
                }
            }
            if (doc.Items is not null)
            {
                foreach (var it in doc.Items)
                {
                    if (it.SpriteItemId > 0 && !string.IsNullOrWhiteSpace(it.RelativePath))
                        _hdItemPathBySpriteId[it.SpriteItemId] = it.RelativePath;
                }
            }
            if (doc.Props is not null)
            {
                foreach (var p in doc.Props)
                {
                    if (!string.IsNullOrWhiteSpace(p.PropKind) && !string.IsNullOrWhiteSpace(p.RelativePath))
                        _hdPropPathByKind[p.PropKind] = p.RelativePath;
                }
            }
            if (doc.Terrains is not null)
            {
                foreach (var t in doc.Terrains)
                {
                    if (!string.IsNullOrWhiteSpace(t.TerrainKind) && !string.IsNullOrWhiteSpace(t.RelativePath))
                        _hdTerrainPathByKind[t.TerrainKind] = t.RelativePath;
                }
            }
            if (doc.Walls is not null)
            {
                foreach (var w in doc.Walls)
                {
                    if (!string.IsNullOrWhiteSpace(w.WallKey) && !string.IsNullOrWhiteSpace(w.RelativePath))
                        _hdWallPathByKey[w.WallKey] = w.RelativePath;
                }
            }
        }
        catch
        {
            // Fallback seguro para sprites legadas se o manifesto estiver ausente ou corrompido
        }
    }

    private Texture2D? TryLoadRepoPng(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(_repoRootDir) || string.IsNullOrWhiteSpace(relativePath))
            return null;
        var full = Path.Combine(_repoRootDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full))
            return null;
        try
        {
            using var fs = File.OpenRead(full);
            return Texture2D.FromStream(_device, fs);
        }
        catch
        {
            return null;
        }
    }

    private static string? ResolveVfxDirectory()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            if (string.IsNullOrWhiteSpace(start))
                continue;
            var dir = new DirectoryInfo(start);
            for (var depth = 0; depth < 7 && dir is not null; depth++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "data", "sprites", "vfx");
                if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "vfx_manifest.json")))
                    return candidate;
            }
        }
        return null;
    }

    private void LoadVfxManifestMetadata()
    {
        if (string.IsNullOrWhiteSpace(_vfxDataRootDir))
            return;
        var path = Path.Combine(_vfxDataRootDir, "vfx_manifest.json");
        if (!File.Exists(path))
            return;
        try
        {
            var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var doc = JsonSerializer.Deserialize<VfxManifestDocument>(File.ReadAllText(path), opts);
            if (doc?.Assets is null)
                return;
            foreach (var a in doc.Assets)
            {
                if (!string.IsNullOrWhiteSpace(a.AssetId))
                    _vfxManifestById[a.AssetId] = a;
            }
        }
        catch
        {
            // Fallback seguro para sintetizador caso manifesto esteja indisponível
        }
    }

    public LoadedAnimeVfxSheet? GetAnimeVfxSheet(string? assetId)
    {
        if (string.IsNullOrWhiteSpace(assetId))
            return null;
        if (_animeVfxCache.TryGetValue(assetId, out var cached))
            return cached;

        if (string.IsNullOrWhiteSpace(_vfxDataRootDir))
        {
            _animeVfxCache[assetId] = null;
            return null;
        }

        var pngPath = Path.Combine(_vfxDataRootDir, assetId + ".png");
        if (!File.Exists(pngPath))
        {
            _animeVfxCache[assetId] = null;
            return null;
        }

        try
        {
            using var fs = File.OpenRead(pngPath);
            var tex = Texture2D.FromStream(_device, fs);
            if (_vfxManifestById.TryGetValue(assetId, out var meta))
            {
                var loaded = new LoadedAnimeVfxSheet(
                    assetId,
                    tex,
                    Math.Max(1, meta.FrameWidth),
                    Math.Max(1, meta.FrameHeight),
                    Math.Max(1, meta.FrameCount),
                    Math.Max(1, meta.Fps),
                    string.Equals(meta.BlendMode, "Additive", StringComparison.OrdinalIgnoreCase));
                _animeVfxCache[assetId] = loaded;
                return loaded;
            }
            var fallbackFrames = tex.Height > 0 && tex.Width >= tex.Height ? Math.Max(1, tex.Width / tex.Height) : 1;
            var fallback = new LoadedAnimeVfxSheet(assetId, tex, tex.Width / fallbackFrames, tex.Height, fallbackFrames, 12, true);
            _animeVfxCache[assetId] = fallback;
            return fallback;
        }
        catch
        {
            _animeVfxCache[assetId] = null;
            return null;
        }
    }

    public (Texture2D Texture, Rectangle SourceRect, int FrameCount, int FrameWidth, int FrameHeight) GetSkillVisualSheetAndFrame0(SkillVisualSpec spec)
    {
        if (!string.IsNullOrWhiteSpace(spec.VfxAssetId) && GetAnimeVfxSheet(spec.VfxAssetId) is { } hd)
        {
            var iconFrameIdx = hd.FrameCount > 1 ? Math.Min(1, hd.FrameCount - 1) : 0;
            return (hd.Texture, new Rectangle(iconFrameIdx * hd.FrameWidth, 0, hd.FrameWidth, hd.FrameHeight), hd.FrameCount, hd.FrameWidth, hd.FrameHeight);
        }
        var proc = GetProceduralSkillVfxSheet(spec);
        var fc = Math.Max(1, proc.Width / 64);
        return (proc, new Rectangle(0, 0, 64, 64), fc, 64, 64);
    }

    private static Texture2D CreateSoftRadialGlowTexture(GraphicsDevice device, int size)
    {
        var pixels = new Color[size * size];
        var half = (size - 1) * 0.5f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = (x - half) / half;
                var dy = (y - half) / half;
                var dist = MathF.Sqrt((dx * dx) + (dy * dy));
                if (dist >= 1.0f) continue;
                var t = 1.0f - dist;
                var smooth = t * t * (3.0f - (2.0f * t));
                var a = (byte)Math.Clamp((int)(smooth * 255f), 0, 255);
                pixels[(y * size) + x] = new Color((byte)255, (byte)215, (byte)155, a);
            }
        }
        var tex = new Texture2D(device, size, size);
        tex.SetData(pixels);
        return tex;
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

    public Texture2D GetTerrainTexture(TerrainTileKind terrain, int animPhase = 0) =>
        GetGroundVariantTexture(terrain, 0, animPhase);

    /// <summary>
    /// Retorna a textura 32x32 do piso com suporte completo às 16 variações (4x4) auditadas de PixelArt/tibia1000
    /// e animação sincronizada de água, água de pântano, cachoeira e lava.
    /// </summary>
    public Texture2D GetGroundVariantTexture(TerrainTileKind terrain, int variant0To15, int animPhase = 0)
    {
        var effPhase = terrain is TerrainTileKind.Water or TerrainTileKind.SwampWater or TerrainTileKind.Lava or TerrainTileKind.Waterfall
            ? (animPhase & 3)
            : 0;
        var key = (terrain, variant0To15 & 15, effPhase);
        if (_groundVariantCache.TryGetValue(key, out var cached))
            return cached;

        Texture2D? tex = null;
        if (_hdTerrainPathByKind.TryGetValue(terrain.ToString(), out var hdTerrainRel))
            tex = TryLoadRepoPng(hdTerrainRel);

        var isFull = _pack is { ItemCount: >= 10000 };
        if (tex is null && _pack is not null && terrain != TerrainTileKind.Waterfall)
        {
            var px = key.Item2 & 3;
            var py = (key.Item2 >> 2) & 3;
            foreach (var id in HeadlessWorldCaptureRenderer.GetGroundItemIdCandidates(terrain, key.Item2, isFull))
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba, effPhase, px, py) && w == 32 && h == 32)
                {
                    tex = RgbaBytesToTexture(rgba, w, h);
                    break;
                }
            }
        }

        if (tex is null)
        {
            var synth = WorldTileSupplementSynthesizer.SynthesizeGroundTile32(terrain, key.Item2, effPhase);
            tex = RgbaBytesToTexture(synth, 32, 32);
        }

        _groundVariantCache[key] = tex;
        return tex;
    }

    public Texture2D GetAutotileSheetTexture(TerrainTileKind invader, int animPhase = 0)
    {
        var isAnim = invader is TerrainTileKind.SwampWater or TerrainTileKind.Lava;
        var ph = isAnim ? (animPhase & 3) : 0;
        var key = (invader, ph);
        if (_autotileSheetCache.TryGetValue(key, out var cached))
            return cached;

        var full = WorldTileSupplementSynthesizer.SynthesizeAutotile12Sheet(invader, isAnim ? 4 : 1);
        byte[] slice;
        if (!isAnim)
        {
            slice = full.Rgba;
        }
        else
        {
            var rowBytes = full.Width * 32 * 4;
            slice = new byte[rowBytes];
            Buffer.BlockCopy(full.Rgba, ph * rowBytes, slice, 0, rowBytes);
        }

        var tex = RgbaBytesToTexture(slice, full.Width, 32);
        _autotileSheetCache[key] = tex;
        return tex;
    }

    public Texture2D GetPropTexture(TilePropKind prop, int variant, int animPhase = 0)
    {
        var key = (prop, variant & 7, animPhase & 3);
        if (_propCache.TryGetValue(key, out var cached))
            return cached;

        var isFull = _pack is { ItemCount: >= 10000 };
        Texture2D? tex = null;
        if (_hdPropPathByKind.TryGetValue(prop.ToString(), out var hdPropRel))
            tex = TryLoadRepoPng(hdPropRel);

        if (tex is null && _pack is not null && isFull && prop is TilePropKind.IndoorBed or TilePropKind.BoatHull)
        {
            var topId = prop == TilePropKind.IndoorBed ? 2487 : 1755;
            var botId = prop == TilePropKind.IndoorBed ? 2488 : 1759;
            if (_pack.TryComposeItem(topId, out var tw, out var th, out var trgba) &&
                _pack.TryComposeItem(botId, out var bw, out var bh, out var brgba) &&
                tw == 32 && th == 32 && bw == 32 && bh == 32)
            {
                var full = new byte[32 * 64 * 4];
                Buffer.BlockCopy(trgba, 0, full, 0, 32 * 32 * 4);
                Buffer.BlockCopy(brgba, 0, full, 32 * 32 * 4, 32 * 32 * 4);
                tex = RgbaBytesToTexture(full, 32, 64);
            }
        }

        if (tex is null && _pack is not null)
        {
            foreach (var id in HeadlessWorldCaptureRenderer.GetPropItemIdCandidates(prop, key.Item2, isFull))
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba, key.Item3) && HasAnyVisiblePixel(rgba))
                {
                    tex = RgbaBytesToTexture(rgba, w, h);
                    break;
                }
            }
        }

        if (tex is null)
        {
            var synth = WorldTileSupplementSynthesizer.SynthesizePropTile32(prop, key.Item3);
            tex = RgbaBytesToTexture(synth, 32, 32);
        }

        _propCache[key] = tex;
        return tex;
    }

    private static bool HasAnyVisiblePixel(byte[] rgba)
    {
        for (var i = 3; i < rgba.Length; i += 4)
        {
            if (rgba[i] > 16)
                return true;
        }
        return false;
    }

    public Texture2D? GetRawPackItemTexture(int clientItemId, int animPhase = 0)
    {
        var key = (clientItemId * 8) + (animPhase & 7);
        if (_rawPackItemCache.TryGetValue(key, out var cached))
            return cached;

        if (_pack is not null && _pack.TryComposeItem(clientItemId, out var w, out var h, out var rgba, animPhase))
        {
            var tex = RgbaBytesToTexture(rgba, w, h);
            _rawPackItemCache[key] = tex;
            return tex;
        }
        return null;
    }

    public Texture2D GetDoorTexture(bool isOpen, bool isVerticalWall)
    {
        var isFull = _pack is { ItemCount: >= 10000 };
        if (isFull)
        {
            var id = (isOpen, isVerticalWall) switch
            {
                (true, false) => 1482,
                (false, false) => 1468,
                (true, true) => 1465,
                (false, true) => 1466
            };
            if (GetRawPackItemTexture(id) is { } tex)
                return tex;
        }
        return GetStoneWallTexture(isVerticalWall ? StoneWallPiece.Vertical : StoneWallPiece.Horizontal);
    }

    public Texture2D GetPillarTexture(sbyte floorZ)
    {
        if (_pack is { ItemCount: >= 10000 } && GetRawPackItemTexture(floorZ < 0 ? 1570 : 2153) is { } tex)
            return tex;
        return GetStoneWallTexture(StoneWallPiece.Pillar);
    }

    public Texture2D GetRampTexture(TerrainTileKind ramp)
    {
        if (_pack is { ItemCount: >= 10000 })
        {
            var id = ramp switch
            {
                TerrainTileKind.RampNorth => 1950,
                TerrainTileKind.RampEast => 1951,
                TerrainTileKind.RampSouth => 1952,
                _ => 1953
            };
            if (GetRawPackItemTexture(id) is { } tex)
                return tex;
        }
        return GetGroundVariantTexture(TerrainTileKind.MountainRock, 0, 0);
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
    public Texture2D GetStoneWallTexture(StoneWallPiece piece) =>
        GetThemedWallTexture(TilePropKind.None, piece);

    /// <summary>
    /// Retorna a sprite orientada correta (Vertical N-S, Horizontal W-E, Corner N+W ou Pillar) para TODAS as 4 famílias de paredes:
    /// Pedra (1450/1451/1454/1452), Bambu/Madeira (1512/1513/1516/1514), Arenito (1745/1744/comp/1748) e Neve/Branca (1281/1282/1285/1283).
    /// </summary>
    public Texture2D GetThemedWallTexture(TilePropKind wallProp, StoneWallPiece piece)
    {
        var key = (wallProp, piece);
        if (_themedWallCache.TryGetValue(key, out var cached))
            return cached;

        Texture2D? tex = null;
        var wallKey = $"{wallProp}_{piece}";
        if (_hdWallPathByKey.TryGetValue(wallKey, out var hdWallRel))
            tex = TryLoadRepoPng(hdWallRel);

        if (tex is null && _pack is not null)
        {
            var isFull = _pack.ItemCount >= 10000;
            if (isFull && wallProp == TilePropKind.SandstoneWall && piece == StoneWallPiece.Corner &&
                _pack.TryComposeItem(1745, out var vw, out var vh, out var vrgba) &&
                _pack.TryComposeItem(1744, out var hw, out var hh, out var hrgba) &&
                vw == hw && vh == hh)
            {
                var merged = new byte[vw * vh * 4];
                Buffer.BlockCopy(vrgba, 0, merged, 0, merged.Length);
                for (var i = 0; i < merged.Length; i += 4)
                {
                    if (hrgba[i + 3] == 0) continue;
                    merged[i] = hrgba[i]; merged[i + 1] = hrgba[i + 1]; merged[i + 2] = hrgba[i + 2]; merged[i + 3] = 255;
                }
                tex = RgbaBytesToTexture(merged, vw, vh);
            }

            if (tex is null)
            {
                int[] candidates = wallProp switch
                {
                    TilePropKind.WoodWall => piece switch
                    {
                        StoneWallPiece.Vertical => isFull ? [1512, 1415] : [935],
                        StoneWallPiece.Horizontal => isFull ? [1513, 1416] : [936],
                        StoneWallPiece.Corner => isFull ? [1516, 1418] : [944, 935],
                        _ => isFull ? [1514, 1417] : [937, 935]
                    },
                    TilePropKind.SandstoneWall => piece switch
                    {
                        StoneWallPiece.Vertical => isFull ? [1745, 1450] : [935],
                        StoneWallPiece.Horizontal => isFull ? [1744, 1451] : [936],
                        StoneWallPiece.Corner => isFull ? [1285, 1454] : [944, 935],
                        _ => isFull ? [1748, 1452] : [937, 935]
                    },
                    TilePropKind.SnowStoneWall => piece switch
                    {
                        StoneWallPiece.Vertical => isFull ? [1281, 1450] : [935],
                        StoneWallPiece.Horizontal => isFull ? [1282, 1451] : [936],
                        StoneWallPiece.Corner => isFull ? [1285, 1454] : [944, 935],
                        _ => isFull ? [1283, 1452] : [937, 935]
                    },
                    _ => piece switch
                    {
                        StoneWallPiece.Vertical => isFull ? [1450, 1294] : [935, 936],
                        StoneWallPiece.Horizontal => isFull ? [1451, 1295] : [936, 935],
                        StoneWallPiece.Corner => isFull ? [1454, 1298] : [944, 945, 935],
                        _ => isFull ? [1452, 1296] : [937, 935]
                    }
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
        }

        tex ??= GetTerrainTexture(TerrainTileKind.StoneWall, 0);
        _themedWallCache[key] = tex;
        return tex;
    }

    /// <summary>
    /// Retorna sprite 3D/2.5D de penhasco real de montanha (cinza 4468..4471 ou vulcânico 1026..1029)
    /// para qualquer tile de MountainMassif bloqueante — nunca mais parecendo piso liso de pedra!
    /// </summary>
    public Texture2D GetMountainCliffTexture(bool isVolcanic, bool openEast, bool openSouth)
    {
        var key = (isVolcanic, openEast, openSouth);
        if (_mountainCliffCache.TryGetValue(key, out var cached))
            return cached;

        Texture2D? tex = null;
        if (_pack is { ItemCount: >= 10000 })
        {
            int[] cands = isVolcanic
                ? (openEast, openSouth) switch
                {
                    (true, true) => [1028, 1029],
                    (true, false) => [1027, 1029],
                    (false, true) => [1026, 1029],
                    _ => [1029, 1026]
                }
                : (openEast, openSouth) switch
                {
                    (true, true) => [4469, 4468],
                    (true, false) => [4471, 4468],
                    (false, true) => [4470, 4468],
                    _ => [4468, 4483]
                };

            foreach (var id in cands)
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba))
                {
                    tex = RgbaBytesToTexture(rgba, w, h);
                    break;
                }
            }
        }

        tex ??= GetGroundVariantTexture(isVolcanic ? TerrainTileKind.VolcanicRock : TerrainTileKind.MountainRock, 0, 0);
        _mountainCliffCache[key] = tex;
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
        if (_hdWallPathByKey.TryGetValue($"Stairs_{piece}", out var hdStairsRel))
            tex = TryLoadRepoPng(hdStairsRel);

        if (tex is null && _pack is not null)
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

        if (requestedOutfitId >= 9001 && requestedOutfitId <= 9999 && TryLoadCustomSummonTexture(requestedOutfitId) is { } customTex)
        {
            _outfitCache[key] = customTex;
            return customTex;
        }

        var tex = ComposeOutfitTexture(requestedOutfitId, tibiaDir, walkPhase & 3);
        _outfitCache[key] = tex;
        return tex;
    }

    private readonly Dictionary<ushort, Texture2D?> _customSummonTextures = [];
    private readonly Dictionary<ushort, Texture2D?> _customSummonWalkSheets = [];

    public bool TryGetCustomSummonWalkFrame(ushort outfitId, int walkPhase, out Texture2D texture, out Rectangle sourceRect) =>
        TryGetHdCreatureFrame(outfitId, walkPhase, out texture, out sourceRect, out _);

    public bool TryGetHdCreatureFrame(ushort outfitId, int walkPhase, out Texture2D texture, out Rectangle sourceRect, out float drawScaleSqm)
    {
        drawScaleSqm = _hdCreaturesByOutfit.TryGetValue(outfitId, out var meta) && meta.DrawScaleSqm > 0.1f
            ? meta.DrawScaleSqm
            : 1.40f;

        if (outfitId >= 9001 && outfitId <= 9999)
        {
            var walkSheet = TryLoadCustomSummonWalkSheet(outfitId);
            if (walkSheet is not null && walkSheet.Height > 0 && walkSheet.Width >= walkSheet.Height)
            {
                var frameCount = Math.Max(1, walkSheet.Width / walkSheet.Height);
                var frameW = walkSheet.Width / frameCount;
                var frameIdx = ((walkPhase % frameCount) + frameCount) % frameCount;
                texture = walkSheet;
                sourceRect = new Rectangle(frameIdx * frameW, 0, frameW, walkSheet.Height);
                return true;
            }

            var staticTex = TryLoadCustomSummonTexture(outfitId);
            if (staticTex is not null)
            {
                texture = staticTex;
                sourceRect = new Rectangle(0, 0, staticTex.Width, staticTex.Height);
                return true;
            }
        }

        texture = null!;
        sourceRect = Rectangle.Empty;
        return false;
    }

    private Texture2D? TryLoadCustomSummonWalkSheet(ushort outfitId)
    {
        if (_customSummonWalkSheets.TryGetValue(outfitId, out var cached))
            return cached;

        Texture2D? loaded = null;
        if (_hdCreaturesByOutfit.TryGetValue(outfitId, out var meta) && !string.IsNullOrWhiteSpace(meta.WalkRelativePath))
            loaded = TryLoadRepoPng(meta.WalkRelativePath);

        if (loaded is null && !string.IsNullOrWhiteSpace(_vfxDataRootDir))
        {
            var spritesDir = Directory.GetParent(_vfxDataRootDir)?.FullName;
            if (!string.IsNullOrWhiteSpace(spritesDir))
            {
                foreach (var folder in new[] { "summons", "creatures", "npcs" })
                {
                    var pngPath = Path.Combine(spritesDir, folder, $"outfit_{outfitId}_walk.png");
                    if (File.Exists(pngPath))
                    {
                        try
                        {
                            using var fs = File.OpenRead(pngPath);
                            loaded = Texture2D.FromStream(_device, fs);
                            break;
                        }
                        catch
                        {
                            loaded = null;
                        }
                    }
                }
            }
        }
        _customSummonWalkSheets[outfitId] = loaded;
        return loaded;
    }

    private Texture2D? TryLoadCustomSummonTexture(ushort outfitId)
    {
        if (_customSummonTextures.TryGetValue(outfitId, out var existing))
            return existing;

        Texture2D? loaded = null;
        if (_hdCreaturesByOutfit.TryGetValue(outfitId, out var meta) && !string.IsNullOrWhiteSpace(meta.RelativePath))
            loaded = TryLoadRepoPng(meta.RelativePath);

        if (loaded is null && !string.IsNullOrWhiteSpace(_vfxDataRootDir))
        {
            var spritesDir = Directory.GetParent(_vfxDataRootDir)?.FullName;
            if (!string.IsNullOrWhiteSpace(spritesDir))
            {
                foreach (var folder in new[] { "summons", "creatures", "npcs" })
                {
                    var pngPath = Path.Combine(spritesDir, folder, $"outfit_{outfitId}.png");
                    if (File.Exists(pngPath))
                    {
                        try
                        {
                            using var fs = File.OpenRead(pngPath);
                            loaded = Texture2D.FromStream(_device, fs);
                            break;
                        }
                        catch
                        {
                            loaded = null;
                        }
                    }
                }
            }
        }
        _customSummonTextures[outfitId] = loaded;
        return loaded;
    }

    public Texture2D GetPoraoRelicTexture(string relicId)
    {
        if (string.IsNullOrWhiteSpace(relicId))
            return _whitePixel;
        if (_poraoRelicCache.TryGetValue(relicId, out var existing))
            return existing ?? _whitePixel;

        Texture2D? loaded = null;
        if (!string.IsNullOrWhiteSpace(_vfxDataRootDir))
        {
            var spritesDir = Directory.GetParent(_vfxDataRootDir)?.FullName;
            if (!string.IsNullOrWhiteSpace(spritesDir))
            {
                var pngPath = Path.Combine(spritesDir, "relics", $"{relicId}.png");
                if (File.Exists(pngPath))
                {
                    try
                    {
                        using var fs = File.OpenRead(pngPath);
                        loaded = Texture2D.FromStream(_device, fs);
                    }
                    catch
                    {
                        loaded = null;
                    }
                }
            }
        }
        _poraoRelicCache[relicId] = loaded;
        return loaded ?? _whitePixel;
    }

    public Texture2D GetItemTexture(ushort spriteItemId)
    {
        if (_itemCache.TryGetValue(spriteItemId, out var cached))
            return cached;

        Texture2D? tex = null;
        if (_hdItemPathBySpriteId.TryGetValue(spriteItemId, out var hdItemRel))
            tex = TryLoadRepoPng(hdItemRel);

        if (tex is null && _pack is not null && spriteItemId > 0 && _pack.TryComposeItem(spriteItemId, out var w, out var h, out var rgba))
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

    public const int TibiaMagicWallClientItemId = 2129;

    /// <summary>
    /// Retorna a sprite clássica da Magic Wall do Tibia (Client ID 2129 / 2128 animada)
    /// para toda e qualquer parede temporária invocada por magias/skills.
    /// </summary>
    public Texture2D GetMagicWallTexture(int animPhase = 0)
    {
        var ph = animPhase & 3;
        var key = (TerrainTileKind.MagicWall, ph);
        if (_terrainCache.TryGetValue(key, out var cached))
            return cached;

        Texture2D? tex = null;
        if (_hdWallPathByKey.TryGetValue("MagicWall", out var hdMagicWallRel))
            tex = TryLoadRepoPng(hdMagicWallRel);

        if (tex is null && _pack is not null)
        {
            var isFull = _pack.ItemCount >= 10000;
            int[] candidates = isFull ? [2129, 2128] : [2129, 2128, 1122];
            foreach (var id in candidates)
            {
                if (_pack.TryComposeItem(id, out var w, out var h, out var rgba, ph))
                {
                    tex = RgbaBytesToTexture(rgba, w, h);
                    break;
                }
            }
        }

        if (tex is null)
        {
            // Fallback procedural azul/ciano brilhante estilo Magic Wall do Tibia (jamais sprite de parede de pedra!)
            var rgba = new byte[32 * 32 * 4];
            for (var y = 0; y < 32; y++)
            {
                for (var x = 0; x < 32; x++)
                {
                    var idx = (y * 32 + x) * 4;
                    var wave = MathF.Sin(((x * 0.42f) + (y * 0.35f) + (ph * 1.4f))) * 0.5f + 0.5f;
                    var border = x < 2 || x >= 30 || y < 2 || y >= 30;
                    rgba[idx + 0] = (byte)(border ? 130 : (byte)(40 + wave * 90));
                    rgba[idx + 1] = (byte)(border ? 235 : (byte)(155 + wave * 85));
                    rgba[idx + 2] = 255;
                    rgba[idx + 3] = (byte)(border ? 245 : 210);
                }
            }
            tex = RgbaBytesToTexture(rgba, 32, 32);
        }

        _terrainCache[key] = tex;
        return tex;
    }

    private Texture2D ComposeTerrainTexture(TerrainTileKind terrain, int phase)
    {
        if (terrain == TerrainTileKind.MagicWall)
            return GetMagicWallTexture(phase);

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
                TerrainTileKind.MagicWall => isFull ? [2129, 2128] : [2129, 2128, 1122],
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
        foreach (var t in _groundVariantCache.Values) t.Dispose();
        foreach (var t in _autotileSheetCache.Values) t.Dispose();
        foreach (var t in _propCache.Values) t.Dispose();
        foreach (var t in _rawPackItemCache.Values) t.Dispose();
        foreach (var t in _stoneWallCache.Values) t.Dispose();
        foreach (var t in _themedWallCache.Values) t.Dispose();
        foreach (var t in _mountainCliffCache.Values) t.Dispose();
        foreach (var t in _stairsCache.Values) t.Dispose();
        foreach (var t in _outfitCache.Values) t.Dispose();
        foreach (var t in _customSummonTextures.Values) t?.Dispose();
        foreach (var t in _customSummonWalkSheets.Values) t?.Dispose();
        foreach (var t in _itemCache.Values) t.Dispose();
        foreach (var t in _poraoRelicCache.Values) t?.Dispose();
        foreach (var t in _vfxCache.Values) t.Dispose();
        foreach (var t in _animeVfxCache.Values) t?.Texture.Dispose();
        _softRadialGlow.Dispose();
        _circleFilled.Dispose();
        _circleRing.Dispose();
        _whitePixel.Dispose();
    }
}

public sealed class HdArtManifestDocument
{
    public int Version { get; set; } = 1;
    public string Style { get; set; } = "TibiaHdPixelArt256";
    public List<HdCreatureArtEntry>? Creatures { get; set; }
    public List<HdItemArtEntry>? Items { get; set; }
    public List<HdPropArtEntry>? Props { get; set; }
    public List<HdTerrainArtEntry>? Terrains { get; set; }
    public List<HdWallArtEntry>? Walls { get; set; }
}

public sealed class HdCreatureArtEntry
{
    public ushort OutfitId { get; set; }
    public string Name { get; set; } = "";
    public string RelativePath { get; set; } = "";
    public string? WalkRelativePath { get; set; }
    public float DrawScaleSqm { get; set; } = 1.35f;
}

public sealed class HdItemArtEntry
{
    public string ItemId { get; set; } = "";
    public ushort SpriteItemId { get; set; }
    public string RelativePath { get; set; } = "";
}

public sealed class HdPropArtEntry
{
    public string PropKind { get; set; } = "";
    public string RelativePath { get; set; } = "";
    public float DrawWidthSqm { get; set; } = 1.0f;
    public float DrawHeightSqm { get; set; } = 1.0f;
}

public sealed class HdTerrainArtEntry
{
    public string TerrainKind { get; set; } = "";
    public string RelativePath { get; set; } = "";
}

public sealed class HdWallArtEntry
{
    public string WallKey { get; set; } = "";
    public string RelativePath { get; set; } = "";
}
