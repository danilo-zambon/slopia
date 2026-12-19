using Microsoft.Xna.Framework;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Mapeamento 100% fidedigno aos sprites originais do Tibia (<c>pixelart/ Tibia.dat + Tibia.spr</c>, com fallback OTSP CC-BY-4.0):
/// - Matriz completa <c>4×4</c> (<see cref="GroundColumns"/> = 16 células) para pisos nativos 32×32 sem perda nem borramento de bordas;
/// - Células nativas <c>64×64</c> (2×2 tiles ancorados no canto inferior-direito <c>(64-w, 64-h)</c>, ZERO downsampling!)
///   para Paredes Isométricas 45° reais (#1450/#1451/#1456, #1512/#1513/#1518, #1294/#1295/#1300, #1536/#1539, #4460..#4462),
///   Portas reais fechando/abrindo (#1651..#1655, #1682..#1685), Árvores reais 64×64 (#3614..#3640, #3742..#3744) com vento suave,
///   Pontes de troncos reais (#1178..#1190), Estátuas (#2027), Forjas (#2535), Fogueiras (#1998) e Magic Forcefields (#1949/#1959)!
/// </summary>
public sealed partial class TibiaTerrainAtlas
{
    private static bool TryPaintOtspGroundTile(TibiaPixelCanvas c, TileType tile, int f)
    {
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        var full = pack.IsFullTibiaClientPack;

        switch (tile)
        {
            case TileType.Grass:
                return BlitOtspGroundPattern(c, pack, 106, f);

            case TileType.SavannaGrass:
                return full
                    ? BlitOtspGroundPattern(c, pack, 293, f)
                    : BlitOtspGroundPattern(c, pack, 101, f);

            case TileType.JungleFloor:
                return full
                    ? BlitOtspGroundPattern(c, pack, 1019, f)
                    : BlitOtspGroundPattern(c, pack, 113, f, new Color(184, 224, 168), 0.16f);

            case TileType.CherryGround:
                if (!BlitOtspGroundPattern(c, pack, full ? 109 : 120, f, full ? null : new Color(240, 210, 232), full ? 0f : 0.24f))
                    return false;
                if ((f % 4) >= 1)
                {
                    var seed = 510 + f * 71;
                    for (var i = 0; i < 4; i++)
                    {
                        var px = 3 + (TibiaPixelCanvas.PixelHash(i, 1, seed) % 26);
                        var py = 3 + (TibiaPixelCanvas.PixelHash(i, 2, seed) % 26);
                        c.BlendPixel(px, py, i % 2 == 0 ? new Color(255, 176, 212, 235) : new Color(255, 218, 236, 220));
                    }
                }
                return true;

            case TileType.Sand:
                return BlitOtspGroundPattern(c, pack, full ? 231 : 126, f);

            case TileType.Swamp:
                return full
                    ? BlitOtspGroundPattern(c, pack, 1020, f)
                    : BlitOtspGroundPattern(c, pack, 137, f, new Color(168, 196, 132), 0.22f);

            case TileType.Snow:
                return BlitOtspGroundPattern(c, pack, full ? 799 : 145, f);

            case TileType.MushroomFloor:
                return full
                    ? BlitOtspGroundPattern(c, pack, 970, f)
                    : BlitOtspGroundPattern(c, pack, 139, f, new Color(188, 150, 228), 0.34f);

            case TileType.GraveyardSoil:
                return full
                    ? BlitOtspGroundPattern(c, pack, 937, f)
                    : BlitOtspGroundPattern(c, pack, 139, f, new Color(152, 158, 174), 0.32f);

            case TileType.AshGround:
                return full
                    ? BlitOtspGroundPattern(c, pack, 837, f)
                    : BlitOtspGroundPattern(c, pack, 143, f, new Color(182, 148, 136), 0.25f);

            case TileType.AbyssGround:
                return full
                    ? BlitOtspGroundPattern(c, pack, 1007, f)
                    : BlitOtspGroundPattern(c, pack, 144, f, new Color(148, 102, 214), 0.36f);

            case TileType.PvpGround:
                return full
                    ? BlitOtspGroundPattern(c, pack, 982, f)
                    : BlitOtspGroundPattern(c, pack, 2298, f, new Color(214, 132, 118), 0.20f);

            case TileType.CaveFloor:
                return full
                    ? BlitOtspGroundPattern(c, pack, 103, f)
                    : BlitOtspGroundPattern(c, pack, 146, f, new Color(158, 166, 178), 0.30f);

            case TileType.Road:
                return BlitOtspGroundPattern(c, pack, full ? 351 : 152, f);

            case TileType.TownFloor:
                // #870 = paralelepípedos cinzas clássicos de Thais/Carlin do Tibia!
                return BlitOtspGroundPattern(c, pack, full ? 870 : 159, f);

            case TileType.HouseFloor:
                // #408 = tábuas de carvalho clássicas do interior das casas do Tibia!
                return BlitOtspGroundPattern(c, pack, full ? 408 : 171, f);

            case TileType.DungeonFloor:
                // #499 = lajes esculpidas 2×2 clássicas de masmorra do Tibia!
                return BlitOtspGroundPattern(c, pack, full ? 499 : 165, f);

            case TileType.RuinsFloor:
                return BlitOtspGroundPattern(c, pack, full ? 416 : 170, f);

            case TileType.Water:
                return full
                    ? BlitAnimatedOtspLiquid(c, pack, itemId: 622, f, tint: null, tintStrength: 0f)
                    : BlitAnimatedOtspLiquid(c, pack, itemId: 2260, f, tint: new Color(146, 214, 255), tintStrength: 0.18f);

            case TileType.DeepWater:
                return full
                    ? BlitAnimatedOtspLiquid(c, pack, itemId: 629, f, tint: null, tintStrength: 0f)
                    : BlitAnimatedOtspLiquid(c, pack, itemId: 2261, f, tint: new Color(68, 118, 196), tintStrength: 0.46f);

            case TileType.Lava:
                if (full && pack.TryGetItem(728, out var lavaThing))
                {
                    var lph = lavaThing.Phases > 0 ? ((f * 2) % lavaThing.Phases) : 0;
                    if (pack.TryComposeItem(728, out var tlw, out var tlh, out var tlRgba, phase: lph))
                    {
                        c.BlitRgba(tlRgba, tlw, tlh, 0, 0, TileSize, TileSize);
                        return true;
                    }
                }
                if (!pack.TryComposeItem(2260, out var lw, out var lh, out var lRgba, phase: f % 3))
                    return false;
                var shifted = ShiftTileSeamless(lRgba, lw, lh, (f * 4) % 32, (f * 2) % 32);
                c.BlitRgbaPaletteMapped(shifted, lw, lh, 0, 0, TileSize, TileSize,
                    new Color(184, 34, 12), new Color(246, 118, 22), new Color(255, 228, 112));
                return true;

            case TileType.Bridge or TileType.Dock:
                return BlitOtspGroundPattern(c, pack, full ? 1152 : 172, f);

            case TileType.MineRail:
                if (!BlitOtspGroundPattern(c, pack, full ? 103 : 146, f, full ? null : new Color(156, 160, 170), full ? 0f : 0.25f))
                    return false;
                if (!full && pack.TryComposeItem(1213, out var rw, out var rh, out var rRgba))
                    c.BlitRgbaFitted(rRgba, rw, rh, 0, 0, TileSize, TileSize, alignBottom: false, maxScale: 1.0f);
                return true;

            case TileType.FlowerBed:
            {
                // #3676..#3680 = tufos reais de flores silvestres 32×32 do Tibia em escala 1:1!
                int[] flowerIds = full ? [3676, 3677, 3678, 3680] : [1315, 1342, 1401, 1423];
                if (!pack.TryComposeItem(flowerIds[f % flowerIds.Length], out var fw, out var fh, out var fRgba))
                    return false;
                if (full)
                    c.BlitRgba(fRgba, fw, fh, 0, 0, TileSize, TileSize);
                else
                    c.BlitRgbaFitted(fRgba, fw, fh, 4, 4, 24, 24, alignBottom: false, maxScale: 1.25f);
                return true;
            }

            case TileType.TrapTile:
                if (!full && pack.TryComposeItem(999, out var tw, out var th, out var tRgba))
                {
                    c.BlitRgbaFitted(tRgba, tw, th, 2, 2, 28, 28, alignBottom: false, tint: new Color(220, 130, 110), tintStrength: 0.35f, maxScale: 1.0f);
                    return true;
                }
                return false;

            case TileType.StairsUp:
                if (full && pack.TryComposeItem(1958, out var suw, out var suh, out var suRgba))
                {
                    // #1958 é 2×2: recorta o quadrante principal dos degraus em nitidez nativa
                    c.BlitRgba(suRgba, suw, suh, 0, 0, TileSize, TileSize, srcX: Math.Max(0, suw - 32), srcY: Math.Max(0, suh - 32), srcW: 32, srcH: 32);
                    return true;
                }
                PaintCleanTibiaStairsUp(c);
                return true;

            case TileType.StairsDown:
                // #412 = alçapão/escada de descida real do Tibia!
                if (pack.TryComposeItem(full ? 412 : 995, out var dw, out var dh, out var dRgba))
                {
                    c.BlitRgba(dRgba, dw, dh, 0, 0, TileSize, TileSize);
                    return true;
                }
                return false;

            case TileType.VoidAir:
                return BlitOtspGroundPattern(c, pack, full ? 410 : 143, f, new Color(24, 30, 48), 0.72f);

            default:
                return false;
        }
    }

    private static bool BlitOtspGroundPattern(
        TibiaPixelCanvas c,
        OtspSpritePack pack,
        int itemId,
        int variant,
        Color? tint = null,
        float tintStrength = 0f)
    {
        if (!pack.TryGetItem(itemId, out var thing))
            return false;

        // Indexa a matriz espacial completa 4×4 (px = variant & 3, py = (variant >> 2) & 3) nativa do Tibia!
        var px = thing.PatternX > 1 ? ((variant & 3) % thing.PatternX) : 0;
        var py = thing.PatternY > 1 ? (((variant >> 2) & 3) % thing.PatternY) : 0;
        if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba, phase: 0, patternX: px, patternY: py))
            return false;

        c.BlitRgba(rgba, w, h, 0, 0, TileSize, TileSize, tint: tint, tintStrength: tintStrength);
        // NUNCA borra as bordas dos terrenos originais do Tibia (já são 100% seamless em matriz 4×4!)
        if (!pack.IsFullTibiaClientPack)
            HarmonizeSeamlessTileEdges(c);
        return true;
    }

    private static void HarmonizeSeamlessTileEdges(TibiaPixelCanvas c)
    {
        for (var y = 0; y < c.Height; y++)
        {
            var left = c.GetPixel(0, y);
            var right = c.GetPixel(c.Width - 1, y);
            if (left.A < 200 || right.A < 200) continue;
            var mid = TibiaPixelCanvas.LerpColor(left, right, 0.5f);
            c.SetPixel(0, y, TibiaPixelCanvas.LerpColor(left, mid, 0.42f));
            c.SetPixel(c.Width - 1, y, TibiaPixelCanvas.LerpColor(right, mid, 0.42f));
        }

        for (var x = 0; x < c.Width; x++)
        {
            var top = c.GetPixel(x, 0);
            var bot = c.GetPixel(x, c.Height - 1);
            if (top.A < 200 || bot.A < 200) continue;
            var mid = TibiaPixelCanvas.LerpColor(top, bot, 0.5f);
            c.SetPixel(x, 0, TibiaPixelCanvas.LerpColor(top, mid, 0.42f));
            c.SetPixel(x, c.Height - 1, TibiaPixelCanvas.LerpColor(bot, mid, 0.42f));
        }
    }

    private static bool BlitAnimatedOtspLiquid(
        TibiaPixelCanvas c,
        OtspSpritePack pack,
        int itemId,
        int frame,
        Color? tint,
        float tintStrength)
    {
        if (!pack.TryGetItem(itemId, out var thing))
            return false;
        var ph = thing.Phases > 1 ? (frame % thing.Phases) : 0;
        if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba, phase: ph))
            return false;
        var shifted = pack.IsFullTibiaClientPack ? rgba : ShiftTileSeamless(rgba, w, h, (frame * 4) % w, (frame * 2) % h);
        c.BlitRgba(shifted, w, h, 0, 0, TileSize, TileSize, tint: tint, tintStrength: tintStrength);
        return true;
    }

    private static byte[] ShiftTileSeamless(byte[] src, int w, int h, int shiftX, int shiftY)
    {
        var dst = new byte[src.Length];
        for (var y = 0; y < h; y++)
        {
            var sy = ((y - shiftY) % h + h) % h;
            for (var x = 0; x < w; x++)
            {
                var sx = ((x - shiftX) % w + w) % w;
                var si = (sy * w + sx) * 4;
                var di = (y * w + x) * 4;
                dst[di] = src[si];
                dst[di + 1] = src[si + 1];
                dst[di + 2] = src[si + 2];
                dst[di + 3] = src[si + 3];
            }
        }
        return dst;
    }

    /// <summary>
    /// Desenha um item 1×1, 2×1, 1×2 ou 2×2 na célula nativa 64×64 ancorado exatamente no canto
    /// inferior-direito <c>(64 - w, 64 - h)</c> com ZERO reamostragem (100% pixels originais do Tibia!).
    /// </summary>
    private static bool BlitNativeTibiaItem64(
        TibiaPixelCanvas c,
        OtspSpritePack pack,
        int itemId,
        int phase = 0,
        Color? tint = null,
        float tintStrength = 0f)
    {
        if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba, phase: phase))
            return false;

        var cropW = Math.Min(64, w);
        var cropH = Math.Min(64, h);
        var srcX = w - cropW;
        var srcY = h - cropH;
        var dstX = 64 - cropW;
        var dstY = 64 - cropH;
        c.BlitRgba(rgba, w, h, dstX, dstY, cropW, cropH, srcX, srcY, cropW, cropH, tint, tintStrength);
        return true;
    }

    // =========================================================================
    // PROPS NATIVOS 64×64 (1:1 PIXEL-PERFECT TIBIA — ZERO DOWNSAMPLING!)
    // =========================================================================
    private static bool TryPaintOtspProp(TibiaPixelCanvas c, PropKind kind, int f)
    {
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        if (!pack.IsFullTibiaClientPack)
        {
            var sub = new TibiaPixelCanvas(32, 48);
            if (!TryPaintLegacyOtspProp32x48(sub, pack, kind, f))
                return false;
            c.BlitFrom(sub, 32, 16);
            return true;
        }

        switch (kind)
        {
            case PropKind.StoneWall:
                return TryPaintOtspConnectedWall(c, ConnectedWallKind.StoneWall, 0);
            case PropKind.WoodWall:
                return TryPaintOtspConnectedWall(c, ConnectedWallKind.WoodWall, 0);
            case PropKind.CaveWall:
                return TryPaintOtspConnectedWall(c, ConnectedWallKind.CaveWall, 0);
            case PropKind.Cliff:
                return TryPaintOtspConnectedWall(c, ConnectedWallKind.Cliff, 0);
            case PropKind.Palisade:
                return TryPaintOtspConnectedWall(c, ConnectedWallKind.Palisade, 0);
            case PropKind.Mountain:
                // #4460 = rochedo/montanha real 64×64 do Tibia!
                return BlitNativeTibiaItem64(c, pack, 4460);

            // PORTAS REAIS 64×64 DO TIBIA (0=Fechada, 1..2=Abrindo, 3=Aberta!)
            case PropKind.Door:
                return PaintNativeTibiaDoor64(c, pack, isWood: false, isVertical: false, openStage: f);
            case PropKind.DoorWood:
                return PaintNativeTibiaDoor64(c, pack, isWood: true, isVertical: false, openStage: f);
            case PropKind.DoorVertical:
                return PaintNativeTibiaDoor64(c, pack, isWood: false, isVertical: true, openStage: f);
            case PropKind.DoorVerticalWood:
                return PaintNativeTibiaDoor64(c, pack, isWood: true, isVertical: true, openStage: f);

            // ÁRVORES REAIS 64×64 DO TIBIA (100% pixels originais + balanço suave da copa inteira ao vento!)
            case PropKind.TreeOak:
                return PaintNativeTibiaTree64(c, pack, 3615, f, lockedRoots: 12, maxSwayX: 2);
            case PropKind.TreePine:
                return PaintNativeTibiaTree64(c, pack, 3614, f, lockedRoots: 12, maxSwayX: 2);
            case PropKind.TreeCherry:
                return PaintNativeTibiaTree64(c, pack, 3618, f, lockedRoots: 12, maxSwayX: 2, cherryPetals: true);
            case PropKind.TreePalm:
                // #3639 = Palmeira real 64×64 do Tibia!
                return PaintNativeTibiaTree64(c, pack, 3639, f, lockedRoots: 14, maxSwayX: 2);
            case PropKind.TreeDead:
                // #3633 = Árvore seca retorcida real 64×64 do Tibia!
                return PaintNativeTibiaTree64(c, pack, 3633, f, lockedRoots: 14, maxSwayX: 1);
            case PropKind.TreeSwamp:
                // #3616 = Salgueiro/árvore de pântano real 64×64 do Tibia!
                return PaintNativeTibiaTree64(c, pack, 3616, f, lockedRoots: 12, maxSwayX: 2);
            case PropKind.TreeMushroom:
                if (pack.TryComposeOutfit(488, tibiaDirection: 2, phase: 0, out var mw, out var mh, out var mRgba))
                {
                    c.BlitRgba(mRgba, mw, mh, 64 - Math.Min(64, mw), 64 - Math.Min(64, mh), Math.Min(64, mw), Math.Min(64, mh));
                    ApplyPixelWindSway(c, f, lockedBottomRows: 12, maxShiftX: 1, clothRipple: false, wholeFoliageBreathe: true);
                    return true;
                }
                return PaintNativeTibiaTree64(c, pack, 3744, f, lockedRoots: 12, maxSwayX: 1);

            case PropKind.Campfire:
                // #1998 = Fogueira real de 5 fases do Tibia!
                return BlitNativeTibiaItem64(c, pack, 1998, phase: f);

            case PropKind.Forge:
                // #2535 = Fornalha/forja medieval real 64×64 do Tibia!
                return BlitNativeTibiaItem64(c, pack, 2535, phase: f);

            case PropKind.Fountain:
                // Fonte monumental 64×64 composta com água animada real do Tibia (#622) na bacia inferior + estátua central (#2025)!
                return PaintNativeTibiaBasinFountain64(c, pack, f);

            case PropKind.Waystone:
                // #1949 = Magic Forcefield azul de 12 fases real do Tibia!
                return BlitNativeTibiaItem64(c, pack, 1949, phase: f * 3);

            case PropKind.TreasureChest:
                return PaintNativeTibiaChest64(c, pack, f);

            case PropKind.Crystal:
                return BlitNativeTibiaItem64(c, pack, 608);

            case PropKind.Monument:
                // #2027 = Estátua dourada do herói em pedestal 64×64 real do Tibia!
                return BlitNativeTibiaItem64(c, pack, 2027);

            case PropKind.Altar:
                // #2118 = Pira/altar flamejante 64×64 de 5 fases real do Tibia!
                return BlitNativeTibiaItem64(c, pack, 2118, phase: f);

            case PropKind.EnemyBanner:
                // #2018 = Estandarte medieval vermelho real 64×64 do Tibia ondulando ao vento!
                if (!BlitNativeTibiaItem64(c, pack, 2018))
                    return false;
                ApplyPixelWindSway(c, f, lockedBottomRows: 18, maxShiftX: 2, clothRipple: true);
                return true;

            case PropKind.DungeonPortal:
                // #1959 = Portal abissal roxo real de 5 fases do Tibia!
                return BlitNativeTibiaItem64(c, pack, 1959, phase: f);

            case PropKind.CorpseRibcage:
                return BlitNativeTibiaItem64(c, pack, 3116);

            case PropKind.BattleSwords:
                return BlitNativeTibiaItem64(c, pack, 3271);

            case PropKind.EventBeacon:
                return BlitNativeTibiaItem64(c, pack, 2115, phase: f);

            default:
                return false;
        }
    }

    private static bool PaintNativeTibiaTree64(
        TibiaPixelCanvas c,
        OtspSpritePack pack,
        int itemId,
        int f,
        int lockedRoots,
        int maxSwayX,
        bool cherryPetals = false)
    {
        if (!BlitNativeTibiaItem64(c, pack, itemId))
            return false;

        ApplyPixelWindSway(c, f, lockedBottomRows: lockedRoots, maxShiftX: maxSwayX, clothRipple: false, wholeFoliageBreathe: true);
        if (cherryPetals)
        {
            c.BlendPixel(22 + f * 4, 30 + f * 5, new Color(255, 184, 220, 235));
            c.BlendPixel(46 - f * 3, 36 + ((f + 2) & 3) * 4, new Color(255, 212, 238, 220));
        }
        return true;
    }

    private static bool PaintNativeTibiaDoor64(TibiaPixelCanvas c, OtspSpritePack pack, bool isWood, bool isVertical, int openStage)
    {
        // No Tibia real (.otbm), o tile da porta empilha a folha da porta (#6853/#6855 H, #6850/#6852 V, #5271/#5272 madeira)
        // junto ao arco da parede (#1482 H / #1484 V), fechando 100% da parede sem vão lateral!
        var (closedId, openId, archId) = (isWood, isVertical) switch
        {
            (false, false) => (6853, 6855, 1482),
            (false, true) => (6850, 6852, 1484),
            (true, false) => (5271, 5272, 0),
            (true, true) => (5273, 5274, 0)
        };

        bool BlitDoorWithArch(TibiaPixelCanvas dst, int doorId)
        {
            var ok = BlitNativeTibiaItem64(dst, pack, doorId);
            if (archId != 0)
                BlitNativeTibiaItem64(dst, pack, archId);
            return ok;
        }

        if (openStage <= 0)
            return BlitDoorWithArch(c, closedId);
        if (openStage >= 2)
            return BlitDoorWithArch(c, openId);

        // Estágio intermediário (1): transição suave entre porta fechada e aberta sob o mesmo arco de pedra
        if (!BlitDoorWithArch(c, openId))
            return false;
        var tmp = new TibiaPixelCanvas(64, 64);
        if (BlitDoorWithArch(tmp, closedId))
        {
            for (var i = 0; i < tmp.Pixels.Length; i++)
            {
                var p = tmp.Pixels[i];
                if (p.A > 0)
                    c.Pixels[i] = TibiaPixelCanvas.LerpColor(c.Pixels[i].A > 0 ? c.Pixels[i] : p, p, 0.5f);
            }
        }
        return true;
    }

    private static bool PaintNativeTibiaChest64(TibiaPixelCanvas c, OtspSpritePack pack, int openStage)
    {
        if (!BlitNativeTibiaItem64(c, pack, 2472))
            return false;
        if (openStage >= 1)
        {
            // Fenda luminosa de moedas de ouro e brilho ao abrir o baú (#2472 em x=32..63, y=32..63)
            var glowA = openStage == 1 ? 80 : (openStage == 2 ? 130 : 170);
            c.FillCircle(48, 46, 9f, new Color(255, 214, 78, glowA));
            c.FillRect(41, 44, 14, 3, new Color(252, 208, 62));
            c.FillRect(43, 44, 10, 1, new Color(255, 246, 172));
        }
        return true;
    }

    private static bool PaintNativeTibiaBasinFountain64(TibiaPixelCanvas c, OtspSpritePack pack, int f)
    {
        // Bacia larga 64×64 no nível inferior usando a água turquesa animada real do Tibia (#622) + borda de pedra real + estátua central (#2025)!
        if (!pack.TryComposeItem(622, out var ww, out var wh, out var waterRgba, phase: (f * 2) % 8))
            return false;

        var stoneHi = new Color(188, 186, 180);
        var stoneMid = new Color(132, 130, 126);
        var stoneDark = new Color(74, 72, 72);
        var outline = new Color(20, 20, 24);

        // Bacia ampla de pedra ocupando o nível inferior inteiro (x=4..59, y=22..61)
        c.FillRect(4, 22, 56, 40, stoneDark);
        c.FillRect(5, 23, 54, 37, stoneMid);
        c.DrawLine(5, 23, 58, 23, stoneHi);
        c.DrawLine(5, 24, 5, 59, stoneHi);
        c.AddOutlineInRect(3, 21, 58, 42, outline);

        // Espelho d'água real do Tibia (#622) preenchendo toda a bacia inferior (x=8..55, y=26..56)
        c.BlitRgba(waterRgba, ww, wh, 8, 26, 24, 30, 0, 0, 24, 30);
        c.BlitRgba(waterRgba, ww, wh, 32, 26, 24, 30, 0, 0, 24, 30);
        c.DrawLine(8, 26, 55, 26, new Color(36, 44, 58));
        c.DrawLine(8, 26, 8, 55, new Color(36, 44, 58));

        // Pedestal central + Estátua/Coluna real do Tibia (#2025) jorrando água para a bacia!
        c.FillRect(24, 30, 16, 16, stoneMid);
        c.DrawLine(24, 30, 39, 30, stoneHi);
        c.AddOutlineInRect(23, 29, 18, 18, outline);
        if (pack.TryComposeItem(2025, out var sw, out var sh, out var statueRgba))
        {
            c.BlitRgba(statueRgba, sw, sh, 16, 6, Math.Min(32, sw), Math.Min(32, sh));
        }

        // Jatos e espuma d'água caindo na bacia ampla inferior
        var drop = f & 1;
        var foam = new Color(230, 250, 255, 230);
        var jet = new Color(132, 224, 252, 215);
        for (var y = 26; y <= 46; y += 2)
        {
            c.BlendPixel(20 - (y > 36 ? 1 : 0), y + drop, (y + f) % 4 == 0 ? foam : jet);
            c.BlendPixel(43 + (y > 36 ? 1 : 0), y + (1 - drop), (y + f) % 4 == 0 ? foam : jet);
        }
        c.FillEllipse(19, 47, 3.2f, 1.5f, foam);
        c.FillEllipse(44, 47, 3.2f, 1.5f, foam);
        return true;
    }

    // =========================================================================
    // PAREDES ISOMÉTRICAS 45° REAIS 64×64 DO TIBIA (16 MÁSCARAS CONECTADAS!)
    // =========================================================================
    private static bool TryPaintOtspConnectedWall(TibiaPixelCanvas c, ConnectedWallKind kind, int mask)
    {
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        if (!pack.IsFullTibiaClientPack)
        {
            var sub = new TibiaPixelCanvas(32, 48);
            if (!TryPaintLegacyOtspConnectedWall32x48(sub, pack, kind, mask))
                return false;
            c.BlitFrom(sub, 32, 16);
            return true;
        }

        var hasN = (mask & MaskN) != 0;
        var hasE = (mask & MaskE) != 0;
        var hasS = (mask & MaskS) != 0;
        var hasW = (mask & MaskW) != 0;

        // Conjuntos de paredes 64×64 reais do Tibia (Vertical, Horizontal, Quina N+W, Pilar):
        // - StoneWall: #1450 (V), #1451 (H), #1456 (Corner), #1452 (Pillar exato da família #1450!)
        // - WoodWall:  #1512 (V), #1513 (H), #1518 (Corner), #1514 (Pillar)
        // - CaveWall:  #1294 (V), #1295 (H), #1300 (Corner), #1296 (Pillar)
        // - Palisade:  #1539 (V), #1536 (H), #1518 (Corner), #1514 (Pillar)
        // - Cliff:     #4460 (V), #4461 (H), #4462 (Corner), #4460 (Pillar)
        var (vertId, horizId, cornerId, pillarId) = kind switch
        {
            ConnectedWallKind.StoneWall => (1450, 1451, 1456, 1452),
            ConnectedWallKind.WoodWall => (1512, 1513, 1518, 1514),
            ConnectedWallKind.CaveWall => (1294, 1295, 1300, 1296),
            ConnectedWallKind.Palisade => (1539, 1536, 1518, 1514),
            ConnectedWallKind.Cliff => (4460, 4461, 4462, 4460),
            _ => (1450, 1451, 1456, 1452)
        };

        // Geometria isométrica 45° exata do Tibia:
        // Cada parede em (mx, my) ancora seu pilar no canto inferior-direito de (mx, my):
        // - Braço Norte (hasN) sobe-esquerda até o pilar de (mx, my-1) -> vertId
        // - Braço Oeste (hasW) vai à esquerda até o pilar de (mx-1, my) -> horizId
        // - Ambos (hasN && hasW) -> cornerId!
        // - Origem Noroeste (!hasN && !hasW): desenha o pilar de canto (no qual os vizinhos Sul e Leste encaixam perfeitamente!),
        //   ou o segmento correspondente se for ponta solta.
        if (hasN && hasW)
            return BlitNativeTibiaItem64(c, pack, cornerId);
        if (hasN)
            return BlitNativeTibiaItem64(c, pack, vertId);
        if (hasW)
            return BlitNativeTibiaItem64(c, pack, horizId);
        if (hasS && hasE)
            return BlitNativeTibiaItem64(c, pack, pillarId);
        if (hasE)
            return BlitNativeTibiaItem64(c, pack, pillarId);
        if (hasS)
            return BlitNativeTibiaItem64(c, pack, pillarId);

        return BlitNativeTibiaItem64(c, pack, pillarId);
    }

    // =========================================================================
    // PONTES & TRILHOS CONECTADOS (COM PONTES DE TRONCOS REAIS DO TIBIA #1178..#1190!)
    // =========================================================================
    private static bool TryPaintOtspConnectedGround(TibiaPixelCanvas c, ConnectedGroundKind kind, int mask)
    {
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        var full = pack.IsFullTibiaClientPack;
        var hasN = (mask & MaskN) != 0;
        var hasE = (mask & MaskE) != 0;
        var hasS = (mask & MaskS) != 0;
        var hasW = (mask & MaskW) != 0;

        switch (kind)
        {
            case ConnectedGroundKind.Road:
                return BlitOtspGroundPattern(c, pack, full ? 351 : 152, mask);

            case ConnectedGroundKind.Bridge:
            {
                var horiz = (hasW || hasE) && !(hasN || hasS);
                if (full)
                {
                    // #1188..#1190 = ponte horizontal real com troncos nas bordas; #1178..#1180 = ponte vertical real do Tibia!
                    var bridgeId = horiz
                        ? (!hasW ? 1188 : (!hasE ? 1190 : 1189))
                        : (!hasN ? 1178 : (!hasS ? 1180 : 1179));
                    if (pack.TryComposeItem(bridgeId, out var bw, out var bh, out var bRgba))
                    {
                        c.BlitRgba(bRgba, bw, bh, 0, 0, TileSize, TileSize);
                        return true;
                    }
                }

                var plankId = horiz ? 172 : 171;
                if (!pack.TryComposeItem(plankId, out var w, out var h, out var rgba))
                    return false;
                c.BlitRgba(rgba, w, h, 0, 0, TileSize, TileSize);
                return true;
            }

            case ConnectedGroundKind.MineRail:
            {
                if (full)
                    return false;
                var railId = (hasW || hasE) && !(hasN || hasS) ? 1212 : 1213;
                if (!pack.TryComposeItem(railId, out var w, out var h, out var rgba))
                    return false;
                c.BlitRgbaFitted(rgba, w, h, 0, 0, TileSize, TileSize, alignBottom: false, maxScale: 1.0f);
                return true;
            }

            default:
                return false;
        }
    }

    // =========================================================================
    // ÁRVORES & MONTANHAS GIGANTES 2×2 (64×96) COM PIXELS REAIS DO TIBIA
    // =========================================================================
    private static bool TryPaintOtspGiantProp(TibiaPixelCanvas c, GiantPropKind kind, int f)
    {
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        var full = pack.IsFullTibiaClientPack;
        if (full && kind == GiantPropKind.GiantTreeMushroom &&
            pack.TryComposeOutfit(488, tibiaDirection: 2, phase: 0, out var omw, out var omh, out var omRgba))
        {
            c.BlitRgba(omRgba, omw, omh, (GiantPropWidth - Math.Min(64, omw)) / 2, GiantPropHeight - Math.Min(64, omh) - 2, Math.Min(64, omw), Math.Min(64, omh));
            ApplyPixelWindSway(c, f, lockedBottomRows: 16, maxShiftX: 2, clothRipple: false, wholeFoliageBreathe: true);
            return true;
        }

        var (itemId, tint, tintStr) = kind switch
        {
            GiantPropKind.GiantTreeOak => (full ? 3625 : 1506, (Color?)null, 0f),         // #3625 = Carvalho ancião colossal do Tibia!
            GiantPropKind.GiantTreeCherry => (full ? 3618 : 1530, (Color?)null, 0f),
            GiantPropKind.GiantTreePine => (full ? 3614 : 1508, (Color?)null, 0f),
            GiantPropKind.GiantTreeSwamp => (full ? 3743 : 1533, (Color?)null, 0f),       // #3743 = Árvore cipó gigante do pântano/selva!
            GiantPropKind.GiantTreeMushroom => (1586, (Color?)null, 0f),
            GiantPropKind.GiantMountain => (full ? 4462 : 940, (Color?)null, 0f),         // #4462 = Maciço rochoso real do Tibia!
            GiantPropKind.GiantVolcanicMountain => (full ? 4465 : 974, new Color(224, 96, 62), 0.30f),
            _ => (0, (Color?)null, 0f)
        };

        if (itemId == 0 || !pack.TryComposeItem(itemId, out var w, out var h, out var rgba))
            return false;

        if (full)
        {
            var cw = Math.Min(GiantPropWidth, w);
            var ch = Math.Min(GiantPropHeight, h);
            c.BlitRgba(rgba, w, h, (GiantPropWidth - cw) / 2, GiantPropHeight - ch - 2, cw, ch, 0, 0, cw, ch, tint, tintStr);
        }
        else
        {
            c.BlitRgbaFitted(rgba, w, h, 0, 12, GiantPropWidth, GiantPropHeight - 14, alignBottom: true, tint: tint, tintStrength: tintStr, maxScale: 1.5f);
        }

        if (kind is GiantPropKind.GiantTreeOak or GiantPropKind.GiantTreeCherry or GiantPropKind.GiantTreePine or GiantPropKind.GiantTreeSwamp or GiantPropKind.GiantTreeMushroom)
        {
            ApplyPixelWindSway(c, f, lockedBottomRows: 16, maxShiftX: 2, clothRipple: false, wholeFoliageBreathe: true);
        }

        return true;
    }

    // =========================================================================
    // FALLBACK OTSP CC-BY-4.0 (32×48) QUANDO A PASTA LOCAL pixelart/ NÃO EXISTE (CI)
    // =========================================================================
    private static bool TryPaintLegacyOtspProp32x48(TibiaPixelCanvas c, OtspSpritePack pack, PropKind kind, int f)
    {
        var pulseAlpha = f switch { 1 => 52, 2 => 84, 3 => 52, _ => 24 };
        switch (kind)
        {
            case PropKind.StoneWall: return TryPaintLegacyOtspConnectedWall32x48(c, pack, ConnectedWallKind.StoneWall, 0);
            case PropKind.WoodWall: return TryPaintLegacyOtspConnectedWall32x48(c, pack, ConnectedWallKind.WoodWall, 0);
            case PropKind.CaveWall: return TryPaintLegacyOtspConnectedWall32x48(c, pack, ConnectedWallKind.CaveWall, 0);
            case PropKind.Cliff: return TryPaintLegacyOtspConnectedWall32x48(c, pack, ConnectedWallKind.Cliff, 0);
            case PropKind.Palisade: return TryPaintLegacyOtspConnectedWall32x48(c, pack, ConnectedWallKind.Palisade, 0);
            case PropKind.Mountain: return BlitOtspPropItem(c, pack, 940, 0, 2, 32, 45);
            case PropKind.TreeOak: return PaintAnimatedTreeProp32x48(c, pack, 1506, f);
            case PropKind.TreePine: return PaintAnimatedTreeProp32x48(c, pack, 1508, f);
            case PropKind.TreeCherry: return PaintAnimatedTreeProp32x48(c, pack, 1530, f);
            case PropKind.TreePalm: return PaintAnimatedTreeProp32x48(c, pack, 2584, f);
            case PropKind.TreeDead: return PaintAnimatedTreeProp32x48(c, pack, 1501, f);
            case PropKind.TreeMushroom: return PaintAnimatedTreeProp32x48(c, pack, 1586, f);
            case PropKind.TreeSwamp: return PaintAnimatedTreeProp32x48(c, pack, 1533, f);
            case PropKind.Campfire: return BlitOtspPropItem(c, pack, 1121, 3, 18, 26, 28);
            case PropKind.Fountain: PaintMonumentalCityFountain(c, f); return true;
            case PropKind.Waystone:
                c.FillCircle(16, 24, 12f, new Color(96, 224, 255, pulseAlpha));
                return BlitOtspPropItem(c, pack, 1299, 0, 2, 32, 45);
            case PropKind.TreasureChest: return BlitOtspPropItem(c, pack, 1111, 2, 18, 28, 28);
            case PropKind.Crystal: return BlitOtspPropItem(c, pack, 1650, 2, 16, 28, 30);
            case PropKind.Monument: return BlitOtspPropItem(c, pack, 1157, 0, 2, 32, 45);
            case PropKind.Altar: return BlitOtspPropItem(c, pack, 1181, 0, 10, 32, 37);
            case PropKind.EnemyBanner:
                if (!BlitOtspPropItem(c, pack, 1179, 0, 4, 32, 43, tint: new Color(240, 86, 86), tintStrength: 0.50f)) return false;
                ApplyPixelWindSway(c, f, lockedBottomRows: 12, maxShiftX: 2, clothRipple: true);
                return true;
            case PropKind.CorpseRibcage: return BlitOtspPropItem(c, pack, 2233, 3, 18, 26, 28);
            case PropKind.BattleSwords: return BlitOtspPropItem(c, pack, 2264, 2, 12 - (f & 1), 28, 32);
            case PropKind.EventBeacon: return BlitOtspPropItem(c, pack, 1281, 0, 2, 32, 45);
            default: return false;
        }
    }

    private static bool TryPaintLegacyOtspConnectedWall32x48(TibiaPixelCanvas c, OtspSpritePack pack, ConnectedWallKind kind, int mask)
    {
        var hasN = (mask & MaskN) != 0;
        var hasS = (mask & MaskS) != 0;
        var (topId, frontId) = kind switch
        {
            ConnectedWallKind.WoodWall => (178, 171),
            ConnectedWallKind.Palisade => (182, 172),
            ConnectedWallKind.CaveWall => (146, 147),
            ConnectedWallKind.Cliff => (148, 149),
            _ => (160, 170)
        };
        if (!pack.TryComposeItem(topId, out var tw, out var th, out var topRgba) ||
            !pack.TryComposeItem(frontId, out var fw, out var fh, out var frontRgba))
            return false;

        var topY = hasN ? 0 : 8;
        c.BlitRgba(topRgba, tw, th, 0, topY, 32, 20 - topY, 0, 0, tw, Math.Min(th, 20 - topY));
        if (hasS)
            c.BlitRgba(topRgba, tw, th, 0, 20, 32, 28, 0, 0, tw, Math.Min(th, 28));
        else
            c.BlitRgba(frontRgba, fw, fh, 0, 20, 32, 28, 0, 0, fw, Math.Min(fh, 28));
        return true;
    }

    private static bool PaintAnimatedTreeProp32x48(TibiaPixelCanvas c, OtspSpritePack pack, int itemId, int f)
    {
        if (!BlitOtspPropItem(c, pack, itemId, 0, 0, 32, 47))
            return false;
        ApplyPixelWindSway(c, f, lockedBottomRows: 8, maxShiftX: 2, clothRipple: false, wholeFoliageBreathe: true);
        return true;
    }

    private static bool BlitOtspPropItem(
        TibiaPixelCanvas c,
        OtspSpritePack pack,
        int itemId,
        int dstX,
        int dstY,
        int dstW,
        int dstH,
        Color? tint = null,
        float tintStrength = 0f,
        int phase = 0)
    {
        if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba, phase: phase))
            return false;
        c.BlitRgbaFitted(rgba, w, h, dstX, dstY, dstW, dstH, alignBottom: true, tint: tint, tintStrength: tintStrength, maxScale: 1.25f);
        return true;
    }

    private static void PaintCleanTibiaStairsUp(TibiaPixelCanvas c)
    {
        var frameDark = new Color(56, 36, 22);
        var woodLit = new Color(172, 122, 72);
        var woodMid = new Color(132, 88, 48);
        var woodDark = new Color(86, 54, 28);
        var railHi = new Color(196, 148, 92);

        c.FillRect(4, 3, 24, 27, new Color(34, 24, 18, 210));
        for (var step = 0; step < 5; step++)
        {
            var sy = 4 + step * 5;
            c.FillRect(6, sy, 20, 3, woodLit);
            c.FillRect(6, sy + 2, 20, 1, woodMid);
            c.FillRect(6, sy + 3, 20, 2, woodDark);
            c.DrawLine(6, sy, 25, sy, railHi);
        }
        c.FillRect(4, 3, 3, 27, woodMid);
        c.FillRect(25, 3, 3, 27, woodMid);
        c.DrawLine(6, 3, 6, 29, frameDark);
        c.DrawLine(27, 3, 27, 29, frameDark);
        c.AddOutlineInRect(3, 2, 26, 29, new Color(22, 16, 14));
    }

    private static void PaintMonumentalCityFountain(TibiaPixelCanvas c, int f)
    {
        var stoneHi = new Color(198, 194, 184);
        var stoneMid = new Color(142, 138, 132);
        var stoneDark = new Color(86, 84, 82);
        var stoneDeep = new Color(46, 46, 50);
        var waterDeep = new Color(28, 108, 174);
        var waterMid = new Color(56, 162, 218);
        var waterLit = new Color(128, 224, 252);
        var foam = new Color(232, 250, 255);

        c.FillEllipseShaded(16, 38, 15.2f, 8.2f, stoneMid, stoneDark, stoneDeep, PixelMaterial.Stone);
        c.FillEllipseShaded(16, 35, 15.0f, 7.6f, stoneHi, stoneMid, stoneDark, PixelMaterial.Stone);
        c.FillEllipseShaded(16, 35, 12.6f, 5.8f, waterLit, waterMid, waterDeep, PixelMaterial.Slime);
        c.FillRectShaded(13, 24, 6, 11, stoneHi, stoneMid, stoneDark, material: PixelMaterial.Stone);
        c.FillEllipseShaded(16, 23, 7.8f, 3.6f, stoneHi, stoneMid, stoneDark, PixelMaterial.Stone);
        c.FillEllipseShaded(16, 22, 6.0f, 2.4f, waterLit, waterMid, waterDeep, PixelMaterial.Slime);
        c.FillRectShaded(14, 12, 4, 10, stoneHi, stoneMid, stoneDark, material: PixelMaterial.Stone);
        c.FillCircleShaded(16, 11, 3.2f, stoneHi, stoneMid, stoneDark, PixelMaterial.Stone);
        var dropShift = f % 2;
        c.DrawLine(16, 9, 13, 6 + dropShift, foam);
        c.DrawLine(16, 9, 19, 6 + ((f + 1) & 1), foam);
        c.AddSelectiveOutlineInRect(0, 3, 32, 44, new Color(22, 24, 30));
    }

    internal static void ApplyPixelWindSway(
        TibiaPixelCanvas c,
        int frame,
        int lockedBottomRows,
        int maxShiftX,
        bool clothRipple,
        bool wholeFoliageBreathe = false)
    {
        var f = ((frame % 4) + 4) % 4;
        if (f == 0)
            return;

        var src = (Color[])c.Pixels.Clone();
        Array.Clear(c.Pixels, 0, c.Pixels.Length);

        var bottomOpaqueY = c.Height - 1;
        var topOpaqueY = 0;
        var foundAny = false;
        for (var y = 0; y < c.Height; y++)
        {
            for (var x = 0; x < c.Width; x++)
            {
                if (src[y * c.Width + x].A >= 24)
                {
                    if (!foundAny) { topOpaqueY = y; foundAny = true; }
                    bottomOpaqueY = y;
                    break;
                }
            }
        }
        if (!foundAny) return;

        var baseRow = Math.Max(topOpaqueY + 2, bottomOpaqueY - lockedBottomRows);
        var span = Math.Max(1, baseRow - topOpaqueY);

        for (var y = 0; y < c.Height; y++)
        {
            var shiftX = 0;
            var shiftY = 0;
            if (y < baseRow)
            {
                var hNorm = Math.Clamp((baseRow - y) / (float)span, 0f, 1f);
                if (clothRipple)
                {
                    var wave = MathF.Sin((hNorm * 4.5f) + (f * MathF.PI * 0.5f));
                    shiftX = (int)MathF.Round(wave * maxShiftX * MathF.Sqrt(hNorm));
                }
                else
                {
                    var curve = MathF.Pow(hNorm, 0.72f);
                    if (f == 1)
                        shiftX = (int)MathF.Round(curve * maxShiftX);
                    else if (f == 3)
                        shiftX = -(int)MathF.Round(curve * maxShiftX);
                    else if (f == 2)
                    {
                        shiftX = hNorm > 0.35f ? (int)MathF.Round(MathF.Sin(hNorm * MathF.PI) * Math.Max(1, maxShiftX * 0.5f)) : 0;
                        if (wholeFoliageBreathe && hNorm > 0.25f)
                            shiftY = 1;
                    }
                }
            }

            var ny = y + shiftY;
            if (ny < 0 || ny >= c.Height)
                continue;

            for (var x = 0; x < c.Width; x++)
            {
                var px = src[y * c.Width + x];
                if (px.A == 0)
                    continue;
                var nx = x + shiftX;
                if (nx >= 0 && nx < c.Width)
                    c.Pixels[ny * c.Width + nx] = px;
            }
        }
    }
}
