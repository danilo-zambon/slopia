using Microsoft.Xna.Framework;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Mapeamento estável, alinhado e autêntico de Terrenos, Transições 12-peças, Muros Conectados, Estradas,
/// Props 3/4 (incluindo Portas animadas 0..3, Baús abrindo 0..3 e Forja completa), e Árvores/Montanhas Gigantes 2×2
/// diretamente a partir do OpenTibia Sprite Pack (CC-BY-4.0: <c>data/sprites/otsp/otsp.dat</c> + <c>otsp.spr</c>).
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
                    ? BlitOtspGroundPattern(c, pack, 108, f, new Color(214, 186, 96), 0.22f)
                    : BlitOtspGroundPattern(c, pack, 101, f);

            case TileType.JungleFloor:
                return full
                    ? BlitOtspGroundPattern(c, pack, 106, f, new Color(34, 108, 44), 0.24f)
                    : BlitOtspGroundPattern(c, pack, 113, f, new Color(184, 224, 168), 0.16f);

            case TileType.CherryGround:
                if (!BlitOtspGroundPattern(c, pack, full ? 106 : 120, f, new Color(232, 184, 214), full ? 0.30f : 0.24f))
                    return false;
                if (f >= 1)
                {
                    var seed = 510 + f * 71;
                    for (var i = 0; i < 5; i++)
                    {
                        var px = 3 + (TibiaPixelCanvas.PixelHash(i, 1, seed) % 26);
                        var py = 3 + (TibiaPixelCanvas.PixelHash(i, 2, seed) % 26);
                        c.BlendPixel(px, py, i % 2 == 0 ? new Color(255, 178, 214, 235) : new Color(255, 220, 238, 220));
                        c.BlendPixel(px + 1, py, new Color(242, 146, 192, 190));
                    }
                }
                return true;

            case TileType.Sand:
                return BlitOtspGroundPattern(c, pack, full ? 231 : 126, f);

            case TileType.Swamp:
                return full
                    ? BlitOtspGroundPattern(c, pack, 4680, f, new Color(76, 104, 52), 0.38f)
                    : BlitOtspGroundPattern(c, pack, 137, f, new Color(168, 196, 132), 0.22f);

            case TileType.Snow:
                if (!BlitOtspGroundPattern(c, pack, full ? 799 : 145, f))
                    return false;
                if (f >= 1)
                {
                    var seed = 620 + f * 53;
                    for (var i = 0; i < 4; i++)
                    {
                        var px = 2 + (TibiaPixelCanvas.PixelHash(i, 1, seed) % 28);
                        var py = 2 + (TibiaPixelCanvas.PixelHash(i, 2, seed) % 28);
                        c.BlendPixel(px, py, new Color(224, 240, 255, 110));
                    }
                }
                return true;

            case TileType.MushroomFloor:
                return BlitOtspGroundPattern(c, pack, full ? 103 : 139, f, new Color(172, 132, 218), 0.36f);

            case TileType.GraveyardSoil:
                return BlitOtspGroundPattern(c, pack, full ? 103 : 139, f, new Color(118, 124, 138), 0.40f);

            case TileType.AshGround:
                return BlitOtspGroundPattern(c, pack, full ? 103 : 143, f, new Color(128, 112, 106), 0.42f);

            case TileType.AbyssGround:
                return BlitOtspGroundPattern(c, pack, full ? 410 : 144, f, new Color(128, 76, 196), 0.38f);

            case TileType.PvpGround:
                return BlitOtspGroundPattern(c, pack, full ? 351 : 2298, f, new Color(196, 104, 88), 0.26f);

            case TileType.CaveFloor:
                return BlitOtspGroundPattern(c, pack, full ? 103 : 146, f, new Color(138, 128, 118), 0.22f);

            case TileType.Road:
                return BlitOtspGroundPattern(c, pack, full ? 351 : 152, f);

            case TileType.TownFloor:
                return BlitOtspGroundPattern(c, pack, full ? 104 : 159, f);

            case TileType.HouseFloor:
                return BlitOtspGroundPattern(c, pack, full ? 356 : 171, f);

            case TileType.DungeonFloor:
                return BlitOtspGroundPattern(c, pack, full ? 410 : 165, f);

            case TileType.RuinsFloor:
                return BlitOtspGroundPattern(c, pack, full ? 416 : 170, f, new Color(206, 198, 182), 0.14f);

            case TileType.Water:
                return full
                    ? BlitAnimatedOtspLiquid(c, pack, itemId: 622, f, tint: null, tintStrength: 0f)
                    : BlitAnimatedOtspLiquid(c, pack, itemId: 2260, f, tint: new Color(146, 214, 255), tintStrength: 0.18f);

            case TileType.DeepWater:
                return full
                    ? BlitAnimatedOtspLiquid(c, pack, itemId: 629, f, tint: null, tintStrength: 0f)
                    : BlitAnimatedOtspLiquid(c, pack, itemId: 2261, f, tint: new Color(68, 118, 196), tintStrength: 0.46f);

            case TileType.Lava:
                if (full && pack.TryComposeItem(727, out var tlw, out var tlh, out var tlRgba, phase: f % 3, patternX: f & 3, patternY: (f >> 1) & 1))
                {
                    c.BlitRgba(tlRgba, tlw, tlh, 0, 0, TileSize, TileSize);
                    HarmonizeSeamlessTileEdges(c);
                    return true;
                }
                if (!pack.TryComposeItem(2260, out var lw, out var lh, out var lRgba, phase: f % 3))
                    return false;
                var shifted = ShiftTileSeamless(lRgba, lw, lh, (f * 4) % 32, (f * 2) % 32);
                c.BlitRgbaPaletteMapped(shifted, lw, lh, 0, 0, TileSize, TileSize,
                    new Color(184, 34, 12), new Color(246, 118, 22), new Color(255, 228, 112));
                return true;

            case TileType.Bridge or TileType.Dock:
                return BlitOtspGroundPattern(c, pack, full ? 356 : 172, f, full ? new Color(168, 124, 78) : null, full ? 0.20f : 0f);

            case TileType.MineRail:
                if (!BlitOtspGroundPattern(c, pack, full ? 103 : 146, f, new Color(156, 160, 170), 0.25f))
                    return false;
                if (!full && pack.TryComposeItem(1213, out var rw, out var rh, out var rRgba))
                    c.BlitRgbaFitted(rRgba, rw, rh, 0, 0, TileSize, TileSize, alignBottom: false, maxScale: 1.0f);
                return true;

            case TileType.FlowerBed:
            {
                int[] flowerIds = full ? [2981, 2984, 3737, 3738] : [1315, 1342, 1401, 1423];
                if (!pack.TryComposeItem(flowerIds[f % flowerIds.Length], out var fw, out var fh, out var fRgba))
                    return false;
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
                PaintCleanTibiaStairsUp(c);
                return true;

            case TileType.StairsDown:
                if (!full && pack.TryComposeItem(995, out var dw, out var dh, out var dRgba))
                {
                    c.BlitRgbaFitted(dRgba, dw, dh, 1, 1, TileSize - 2, TileSize - 2, alignBottom: false, maxScale: 1.0f);
                    return true;
                }
                return false;

            case TileType.VoidAir:
                return BlitOtspGroundPattern(c, pack, full ? 410 : 143, f, new Color(28, 38, 68), 0.65f);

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
        var px = thing.PatternX > 1 ? (variant % thing.PatternX) : 0;
        var py = thing.PatternY > 1 ? ((variant / Math.Max(1, (int)thing.PatternX)) % thing.PatternY) : 0;
        if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba, phase: 0, patternX: px, patternY: py))
            return false;
        c.BlitRgba(rgba, w, h, 0, 0, TileSize, TileSize, tint: tint, tintStrength: tintStrength);
        // Harmoniza suavemente a borda externa de 1px (esq<->dir e topo<->base) para eliminar divisórias entre tiles!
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

    private static bool BlitOtspGroundVariant(
        TibiaPixelCanvas c,
        OtspSpritePack pack,
        int[] itemIds,
        int frame,
        Color? tint = null,
        float tintStrength = 0f)
    {
        var id = itemIds[((frame % itemIds.Length) + itemIds.Length) % itemIds.Length];
        if (!pack.TryComposeItem(id, out var w, out var h, out var rgba))
            return false;
        c.BlitRgba(rgba, w, h, 0, 0, TileSize, TileSize, tint: tint, tintStrength: tintStrength);
        HarmonizeSeamlessTileEdges(c);
        return true;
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
        var ph = thing.Phases > 1 ? ((frame * Math.Max(1, thing.Phases / 4)) % thing.Phases) : 0;
        if (!pack.TryComposeItem(itemId, out var w, out var h, out var rgba, phase: ph))
            return false;
        var shifted = thing.Phases >= 6 ? rgba : ShiftTileSeamless(rgba, w, h, (frame * 4) % w, (frame * 2) % h);
        c.BlitRgba(shifted, w, h, 0, 0, TileSize, TileSize, tint: tint, tintStrength: tintStrength);
        if (thing.Phases >= 6)
            HarmonizeSeamlessTileEdges(c);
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

    // =========================================================================
    // PROPS 3/4 (32×48) ALINHADOS + ANIMAÇÕES REAIS DE PORTA (0..3) & BAÚ (0..3)
    // =========================================================================
    private static bool TryPaintOtspProp(TibiaPixelCanvas c, PropKind kind, int f)
    {
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        var full = pack.IsFullTibiaClientPack;
        var pulseAlpha = f switch { 1 => 52, 2 => 84, 3 => 52, _ => 24 };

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
                return BlitOtspPropItem(c, pack, full ? 3608 : 940, 0, 2, 32, 45);

            // PORTAS 100% ALINHADAS COM AS PAREDES + 4 ESTÁGIOS DE ANIMAÇÃO (0=Fechada -> 1=Entreaberta -> 2=Quase Aberta -> 3=Aberta!)
            case PropKind.Door:
                return PaintAlignedAnimatedDoor(c, pack, isWoodWall: false, isVertical: false, openStage: f);
            case PropKind.DoorWood:
                return PaintAlignedAnimatedDoor(c, pack, isWoodWall: true, isVertical: false, openStage: f);
            case PropKind.DoorVertical:
                return PaintAlignedAnimatedDoor(c, pack, isWoodWall: false, isVertical: true, openStage: f);
            case PropKind.DoorVerticalWood:
                return PaintAlignedAnimatedDoor(c, pack, isWoodWall: true, isVertical: true, openStage: f);

            // Árvores reais do Tibia (pixelart/) animadas em corpo inteiro ao vento (4 quadros)!
            case PropKind.TreeOak:
                return PaintAnimatedTreeProp(c, pack, full ? 3614 : 1506, f, biomeFx: 0);
            case PropKind.TreePine:
                return PaintAnimatedTreeProp(c, pack, full ? 3615 : 1508, f, biomeFx: 2);
            case PropKind.TreeCherry:
                return PaintAnimatedTreeProp(c, pack, full ? 3618 : 1530, f, biomeFx: 1);
            case PropKind.TreePalm:
                return PaintAnimatedTreeProp(c, pack, full ? 3687 : 2584, f, biomeFx: 0, maxSwayX: 2);
            case PropKind.TreeDead:
                return PaintAnimatedTreeProp(c, pack, full ? 3619 : 1501, f, biomeFx: 0, maxSwayX: 1, yOff: 2, targetH: 45);
            case PropKind.TreeMushroom:
                if (full && pack.TryComposeOutfit(488, tibiaDirection: 2, phase: 0, out var mw, out var mh, out var mRgba))
                {
                    c.BlitRgbaFitted(mRgba, mw, mh, 1, 4, 30, 43, alignBottom: true, maxScale: 1.15f);
                    ApplyPixelWindSway(c, f, lockedBottomRows: 8, maxShiftX: 1, clothRipple: false, wholeFoliageBreathe: true);
                    var glowA = f switch { 1 => 56, 2 => 88, 3 => 56, _ => 28 };
                    c.FillCircle(16, 24, 10f, new Color(148, 250, 236, glowA));
                    return true;
                }
                return PaintAnimatedTreeProp(c, pack, 1586, f, biomeFx: 3, maxSwayX: 1, yOff: 4, targetH: 43);
            case PropKind.TreeSwamp:
                return PaintAnimatedTreeProp(c, pack, full ? 3617 : 1533, f, biomeFx: 0);

            // Fogueira real do Tibia (#1998 com 5 fases nativas!)
            case PropKind.Campfire:
            {
                if (full)
                {
                    return BlitOtspPropItem(c, pack, 1998, 2, 16, 28, 30, phase: f);
                }
                if (!BlitOtspPropItem(c, pack, 1121, 3, 18, 26, 28)) return false;
                var flameY = 27 - (f & 1);
                c.FillCircle(16, flameY, 6.5f, new Color(255, 148, 36, pulseAlpha));
                c.FillEllipse(16 + (f == 1 ? -1 : (f == 3 ? 1 : 0)), flameY - 1, 3.2f, 4.5f, new Color(255, 198, 64, 150));
                return true;
            }

            case PropKind.Forge:
            {
                c.FillRect(5, 16, 22, 29, new Color(82, 84, 96));
                c.FillRect(6, 16, 20, 4, new Color(132, 134, 146));
                c.FillRect(11, 5, 10, 12, new Color(74, 76, 88));
                c.FillRect(10, 4, 12, 3, new Color(118, 120, 132));
                c.FillRect(9, 28, 14, 13, new Color(34, 16, 14));
                c.FillEllipse(16, 36, 5.5f, 3.8f, new Color(255, 104, 24));
                c.FillEllipse(16 + (f == 1 ? -1 : f == 3 ? 1 : 0), 34, 4.0f, 3.2f, new Color(255, 206, 68));
                c.FillCircle(16, 33, 6.5f, new Color(255, 136, 32, pulseAlpha));
                c.FillRect(19, 39, 9, 4, new Color(148, 156, 174));
                c.FillRect(20, 39, 7, 2, new Color(198, 208, 226));
                c.FillRect(21, 43, 5, 3, new Color(72, 76, 92));
                c.AddOutlineInRect(4, 3, 24, 44, new Color(20, 16, 22));
                c.BlendPixel(14 + (f % 3), 2 - (f & 1), new Color(210, 206, 220, 145));
                c.BlendPixel(17 - (f % 2), 1, new Color(186, 182, 198, 105));
                return true;
            }

            case PropKind.Fountain:
                PaintMonumentalCityFountain(c, f);
                return true;

            // Waystone = Teleporte azul icônico do Tibia (#1949, 12 fases nativas!) sobre pedestal de pedra
            case PropKind.Waystone:
                c.FillCircle(16, 24, 12f, new Color(96, 224, 255, pulseAlpha));
                if (full)
                {
                    BlitOtspPropItem(c, pack, 2031, 2, 12, 28, 34);
                    return BlitOtspPropItem(c, pack, 1949, 2, 16, 28, 28, phase: f * 3);
                }
                return BlitOtspPropItem(c, pack, 1299, 0, 2, 32, 45);

            case PropKind.TreasureChest:
                return PaintAnimatedTreasureChest(c, pack, openStage: f);

            case PropKind.Crystal:
                c.FillCircle(16, 29, 10f, new Color(118, 214, 255, pulseAlpha));
                if (!BlitOtspPropItem(c, pack, full ? 942 : 1650, 2, 16, 28, 30)) return false;
                c.BlendPixel(13 + ((f * 2) % 7), 22 + (f & 1) * 3, new Color(240, 252, 255, 235));
                c.BlendPixel(19 - (f % 4), 29 - (f % 3), new Color(172, 240, 255, 215));
                return true;

            case PropKind.Monument:
                if (!BlitOtspPropItem(c, pack, full ? 2031 : 1157, 0, 2, 32, 45)) return false;
                if (f is 1 or 2)
                    c.BlendPixel(15 + (f & 1) * 2, 12 + (f & 1) * 2, new Color(255, 244, 192, 210));
                return true;

            case PropKind.Altar:
                c.FillCircle(16, 24, 9.5f, new Color(255, 206, 98, pulseAlpha));
                if (full)
                {
                    return BlitOtspPropItem(c, pack, 2118, 0, 6, 32, 41, phase: f);
                }
                if (!BlitOtspPropItem(c, pack, 1181, 0, 10, 32, 37)) return false;
                c.FillEllipse(16 + (f == 1 ? -1 : f == 3 ? 1 : 0), 17 - (f & 1), 2.2f, 3.0f, new Color(255, 218, 96, 175));
                c.BlendPixel(16, 15 - (f & 1), new Color(255, 250, 200, 240));
                return true;

            case PropKind.EnemyBanner:
            {
                if (!BlitOtspPropItem(c, pack, full ? 2034 : 1179, 0, 4, 32, 43, tint: new Color(240, 86, 86), tintStrength: full ? 0.32f : 0.50f))
                    return false;
                ApplyPixelWindSway(c, f, lockedBottomRows: 12, maxShiftX: 2, clothRipple: true);
                return true;
            }

            // Portal de Masmorra = Magic Forcefield espiral roxo/azul real do Tibia (#1959 / #1949)!
            case PropKind.DungeonPortal:
                c.FillCircle(16, 30, 13f, new Color(176, 88, 255, pulseAlpha + 24));
                if (full && BlitOtspPropItem(c, pack, 1959, 1, 14, 30, 30, phase: f))
                    return true;
                if (!pack.TryComposeItem(1122, out var pw, out var ph, out var pRgba))
                    return false;
                c.BlitRgbaPaletteMapped(pRgba, pw, ph, 2, 16, 28, 28,
                    new Color(112, 44, 204), new Color(182, 102, 255), new Color(224, 242, 255), flipX: (f & 1) == 1);
                return true;

            case PropKind.CorpseRibcage:
                return BlitOtspPropItem(c, pack, full ? 3116 : 2233, 3, 18, 26, 28);

            case PropKind.BattleSwords:
                return BlitOtspPropItem(c, pack, full ? 3271 : 2264, 2, 12 - (f & 1), 28, 32);

            case PropKind.EventBeacon:
                c.FillCircle(16, 24, 12f, new Color(255, 206, 86, pulseAlpha));
                return BlitOtspPropItem(c, pack, full ? 2033 : 1281, 0, 2, 32, 45, tint: new Color(255, 214, 92), tintStrength: 0.35f);

            default:
                return false;
        }
    }

    /// <summary>
    /// Desenha uma Porta 100% alinhada com os muros conectados OTSP (mesmo topY=10..21 e frontY=22..47!)
    /// com animação real de abertura em 4 estágios: 0=Fechada, 1=Semi-aberta, 2=Quase aberta, 3=Totalmente aberta!
    /// </summary>
    private static bool PaintAlignedAnimatedDoor(TibiaPixelCanvas c, OtspSpritePack pack, bool isWoodWall, bool isVertical, int openStage)
    {
        var full = pack.IsFullTibiaClientPack;
        var topId = full ? (isWoodWall ? 356 : 104) : (isWoodWall ? 178 : 160);
        var frontId = full ? (isWoodWall ? 356 : 416) : (isWoodWall ? 171 : 170);
        var doorPlankId = full ? 356 : 172;
        if (!pack.TryComposeItem(topId, out var tw, out var th, out var topRgba) ||
            !pack.TryComposeItem(frontId, out var fw, out var fh, out var frontRgba) ||
            !pack.TryComposeItem(doorPlankId, out var dw, out var dh, out var doorWoodRgba))
        {
            return false;
        }

        var outline = new Color(20, 16, 20);
        var frameDark = new Color(56, 36, 20);
        var frameLit = new Color(148, 104, 62);
        var iron = new Color(68, 72, 82);
        var goldHandle = new Color(246, 206, 78);
        var stage = Math.Clamp(openStage, 0, 3);

        if (!isVertical)
        {
            // Parede horizontal (E-W): alinha exatamente com topY=10..21 e frontY=22..47 do muro conectado!
            c.BlitRgba(topRgba, tw, th, 0, 10, 32, 12, 0, 0, tw, 12);
            c.DrawLine(0, 10, 31, 10, outline);
            c.DrawLine(0, 11, 31, 11, new Color(255, 250, 240, 100));

            // Pilares esquerdo e direito do muro (x=0..4 e x=27..31)
            c.BlitRgba(frontRgba, fw, fh, 0, 22, 5, 25, 0, 0, 5, 25);
            c.BlitRgba(frontRgba, fw, fh, 27, 22, 5, 25, 27, 0, 5, 25);
            c.DrawLine(0, 22, 31, 22, new Color(230, 226, 218, 120));

            // Batente de madeira ao redor do vão (x=5..26, y=22..47)
            c.FillRect(5, 22, 22, 2, frameDark);
            c.FillRect(5, 22, 2, 25, frameDark);
            c.FillRect(25, 22, 2, 25, frameDark);
            c.DrawLine(6, 23, 25, 23, frameLit);

            // Vão interno da passagem (escurecido suavemente quando a porta abre)
            c.FillRect(7, 24, 18, 23, new Color(18, 16, 22, stage == 0 ? 220 : 110));

            // Folha da porta girando para a esquerda conforme openStage (0=18px cheia -> 1=13px -> 2=7px -> 3=3px encostada!)
            var leafW = stage switch { 0 => 18, 1 => 13, 2 => 7, _ => 3 };
            c.BlitRgba(doorWoodRgba, dw, dh, 7, 24, leafW, 23, 0, 0, Math.Min(dw, leafW + 6), 23);
            c.DrawLine(7, 24, 7 + leafW - 1, 24, frameLit);
            c.DrawLine(7 + leafW - 1, 24, 7 + leafW - 1, 46, outline);

            // Dobradiças de ferro na esquerda + maçaneta dourada na borda móvel
            c.FillRect(7, 28, Math.Min(3, leafW), 2, iron);
            c.FillRect(7, 40, Math.Min(3, leafW), 2, iron);
            if (leafW >= 5)
            {
                c.FillRect(7 + leafW - 3, 35, 2, 2, goldHandle);
            }

            // Soleira limpa na base
            c.DrawLine(0, 47, 5, 47, outline);
            c.DrawLine(26, 47, 31, 47, outline);
        }
        else
        {
            // Parede vertical (N-S): topo contínuo no centro-esquerda/direita e passagem no meio!
            c.BlitRgba(topRgba, tw, th, 0, 0, 32, 12, 0, 0, tw, 12);
            c.BlitRgba(topRgba, tw, th, 0, 36, 32, 12, 0, 0, tw, 12);
            c.DrawLine(0, 0, 0, 47, outline);
            c.DrawLine(31, 0, 31, 47, outline);

            // Batentes superior e inferior do vão vertical (y=12..36)
            c.FillRect(4, 12, 24, 3, frameDark);
            c.FillRect(4, 34, 24, 3, frameDark);
            c.DrawLine(5, 13, 26, 13, frameLit);

            // Vão interno
            c.FillRect(6, 15, 20, 19, new Color(18, 16, 22, stage == 0 ? 210 : 95));

            // Folha vertical retraindo para cima conforme abre (0=19px -> 1=13px -> 2=7px -> 3=3px)
            var leafH = stage switch { 0 => 19, 1 => 13, 2 => 7, _ => 3 };
            c.BlitRgba(doorWoodRgba, dw, dh, 8, 15, 16, leafH, 0, 0, 16, Math.Min(dh, leafH + 6));
            c.DrawLine(8, 15 + leafH - 1, 23, 15 + leafH - 1, outline);
            if (leafH >= 6)
            {
                c.FillRect(20, 15 + leafH - 4, 2, 2, goldHandle);
            }
        }

        return true;
    }

    /// <summary>
    /// Desenha o Baú de Tesouro OTSP (#1111) perfeitamente alinhado com 4 quadros de animação de abertura:
    /// 0 = Fechado, 1 = Tampa entreaberta com fenda dourada, 2 = Aberto cheio de tesouro, 3 = Aberto cintilando!
    /// </summary>
    private static bool PaintAnimatedTreasureChest(TibiaPixelCanvas c, OtspSpritePack pack, int openStage)
    {
        var chestId = pack.IsFullTibiaClientPack ? 2472 : 1111;
        if (!pack.TryComposeItem(chestId, out var w, out var h, out var rgba))
            return false;

        var stage = Math.Clamp(openStage, 0, 3);
        if (stage == 0)
        {
            c.BlitRgbaFitted(rgba, w, h, 2, 18, 28, 28, alignBottom: true, maxScale: 1.0f);
            return true;
        }

        // Em estágios abertos (1..3): base do baú no chão + tampa erguida para trás + brilho dourado saindo!
        var glowAlpha = stage == 1 ? 85 : (stage == 2 ? 130 : 175);
        c.FillCircle(16, 27, stage == 1 ? 9f : 13f, new Color(255, 218, 84, glowAlpha));

        // Desenha o baú OTSP como base firme
        c.BlitRgbaFitted(rgba, w, h, 2, 20, 28, 26, alignBottom: true, maxScale: 1.0f);

        var lidLift = stage == 1 ? 3 : 7;
        // Abertura escura + pilha de moedas/gemas douradas brilhando por dentro
        c.FillRect(7, 29 - (stage >= 2 ? 2 : 0), 18, stage == 1 ? 3 : 6, new Color(46, 24, 14));
        c.FillRect(8, 30 - (stage >= 2 ? 2 : 0), 16, stage == 1 ? 2 : 5, new Color(246, 198, 56));
        c.FillRect(10, 29 - (stage >= 2 ? 2 : 0), 12, 2, new Color(255, 242, 152));
        if (stage >= 2)
        {
            c.SetPixel(12, 28, new Color(110, 234, 255));
            c.SetPixel(19, 29, new Color(255, 96, 148));
        }

        // Tampa vermelha & dourada erguida acima do baú
        c.FillRect(6, 22 - lidLift, 20, 6, new Color(172, 34, 34));
        c.DrawLine(6, 22 - lidLift, 25, 22 - lidLift, new Color(246, 204, 72));
        c.DrawLine(6, 27 - lidLift, 25, 27 - lidLift, new Color(246, 204, 72));
        c.DrawLine(5, 22 - lidLift, 5, 27 - lidLift, new Color(24, 16, 20));
        c.DrawLine(26, 22 - lidLift, 26, 27 - lidLift, new Color(24, 16, 20));

        // Faíscas subindo quando totalmente aberto
        if (stage >= 2)
        {
            var sy = stage == 3 ? 11 : 14;
            c.SetPixel(11, sy, Color.White);
            c.SetPixel(16, sy - 2, new Color(255, 244, 156));
            c.SetPixel(21, sy + 1, Color.White);
        }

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

    // =========================================================================
    // MUROS CONECTADOS (16 MÁSCARAS) 100% CONTÍNUOS COM TEXTURA REAL DO OTSP!
    // =========================================================================
    private static bool TryPaintOtspConnectedWall(TibiaPixelCanvas c, ConnectedWallKind kind, int mask)
    {
        var pack = OtspSpritePack.Preferred;
        if (pack is null)
            return false;

        var full = pack.IsFullTibiaClientPack;
        var hasN = (mask & MaskN) != 0;
        var hasE = (mask & MaskE) != 0;
        var hasS = (mask & MaskS) != 0;
        var hasW = (mask & MaskW) != 0;

        var (topId, frontId, tintTop, tintFront, topStr, frontStr, rimLight, baseShade) = kind switch
        {
            ConnectedWallKind.StoneWall => (full ? 104 : 160, full ? 416 : 170, new Color(242, 238, 228), new Color(96, 102, 122), 0.28f, 0.48f, new Color(255, 252, 240, 190), new Color(18, 20, 30, 195)),
            ConnectedWallKind.WoodWall => (full ? 405 : 178, full ? 356 : 171, new Color(232, 188, 134), new Color(112, 70, 40), 0.26f, 0.48f, new Color(255, 232, 186, 180), new Color(34, 18, 10, 195)),
            ConnectedWallKind.Palisade => (full ? 405 : 182, full ? 356 : 172, new Color(216, 174, 116), new Color(92, 58, 34), 0.28f, 0.50f, new Color(248, 214, 154, 175), new Color(26, 14, 10, 200)),
            ConnectedWallKind.CaveWall => (full ? 103 : 146, full ? 410 : 147, new Color(116, 112, 128), new Color(46, 46, 62), 0.48f, 0.64f, new Color(204, 210, 228, 180), new Color(10, 10, 18, 220)),
            ConnectedWallKind.Cliff => (full ? 104 : 148, full ? 351 : 149, new Color(206, 172, 130), new Color(92, 64, 46), 0.36f, 0.54f, new Color(246, 220, 182, 175), new Color(26, 16, 12, 205)),
            _ => (full ? 104 : 160, full ? 416 : 170, new Color(236, 236, 236), new Color(104, 106, 122), 0.24f, 0.46f, new Color(255, 250, 240, 175), new Color(18, 18, 24, 190))
        };

        if (!pack.TryComposeItem(topId, out var tw, out var th, out var topRgba) ||
            !pack.TryComposeItem(frontId, out var fw, out var fh, out var frontRgba))
        {
            return false;
        }

        var topY = hasN ? 0 : 7;
        var frontY = 19;
        var outline = new Color(16, 14, 20);
        // Largura da face lateral Leste oblíqua 45° (clássica projeção NW→SE do Tibia!)
        var eastSideW = hasE ? 0 : 6;
        var frontW = 32 - eastSideW;

        // 1. Topo elevado da parede (iluminado a Noroeste, bem destacado do chão!)
        c.BlitRgba(topRgba, tw, th, 0, topY, frontW, frontY - topY, 0, 0, Math.Min(tw, frontW), Math.Min(th, frontY - topY), tintTop, topStr);

        if (hasS)
        {
            // Segmento vertical contínuo: topo + face lateral Leste sombreada em 45° para profundidade real!
            c.BlitRgba(topRgba, tw, th, 0, frontY, frontW, PropHeight - frontY, 0, 0, Math.Min(tw, frontW), Math.Min(th, PropHeight - frontY), tintTop, topStr);
            if (!hasW)
                c.FillRect(2, topY + 2, 2, PropHeight - topY - 2, new Color(255, 250, 236, 56));
        }
        else
        {
            // 2. Face vertical Sul (25–38% mais escura que o topo + fiadas de tijolos/tábuas + quina luminosa + rodapé escuro!)
            c.BlitRgba(frontRgba, fw, fh, 0, frontY, frontW, PropHeight - frontY, 0, 0, Math.Min(fw, frontW), Math.Min(fh, PropHeight - frontY), tintFront, frontStr);
            // Fiadas de alvenaria / tábuas horizontais + juntas verticais alternadas estilo Tibia
            for (var fy = frontY + 7; fy < PropHeight - 5; fy += 7)
            {
                c.DrawLine(1, fy, frontW - 1, fy, new Color(16, 14, 22, 92));
                c.DrawLine(1, fy + 1, frontW - 1, fy + 1, new Color(255, 248, 234, 34));
                var brickOff = (((fy - frontY) / 7) & 1) == 0 ? 7 : 15;
                for (var bx = brickOff; bx < frontW - 2; bx += 14)
                    c.DrawLine(bx, fy, bx, Math.Min(PropHeight - 4, fy + 6), new Color(16, 14, 22, 80));
            }
            // Quina superior nítida separando topo da face frontal
            c.DrawLine(0, frontY - 1, frontW - 1, frontY - 1, outline);
            c.DrawLine(0, frontY, frontW - 1, frontY, rimLight);
            // Rodapé escuro ancorando firmemente a parede no piso
            c.FillRect(0, PropHeight - 4, frontW, 2, baseShade);
            c.DrawLine(0, PropHeight - 2, frontW - 1, PropHeight - 2, outline);
            c.DrawLine(0, PropHeight - 1, frontW - 1, PropHeight - 1, outline);
        }

        // 3. Face Lateral Leste Oblíqua 45° (quando não há parede à Leste: sombra lateral profunda NW→SE estilo Tibia!)
        if (!hasE)
        {
            var sideX = frontW;
            c.BlitRgba(frontRgba, fw, fh, sideX, topY + 2, eastSideW, PropHeight - topY - 2, 0, 0, eastSideW, Math.Min(fh, PropHeight - topY - 2), tintFront, Math.Min(0.82f, frontStr + 0.24f));
            // Escurece progressivamente para criar a sombra lateral oblíqua característica das casas do Tibia
            c.FillRect(sideX, topY + 2, eastSideW, PropHeight - topY - 2, new Color(12, 14, 24, 96));
            // Linha diagonal 45° no topo ligando quina NW→NE
            for (var d = 0; d < eastSideW; d++)
            {
                if (!hasN)
                {
                    c.SetPixel(sideX + d, Math.Min(PropHeight - 1, topY + d), outline);
                    if (topY + d + 1 < PropHeight)
                        c.SetPixel(sideX + d, topY + d + 1, rimLight);
                }
                if (!hasS)
                {
                    var diagY = Math.Min(PropHeight - 1, frontY + d);
                    c.SetPixel(sideX + d, diagY, outline);
                    c.SetPixel(sideX + d, PropHeight - 1, outline);
                    c.SetPixel(sideX + d, PropHeight - 2, outline);
                }
            }
            // Aresta vertical separando face frontal da face lateral Leste
            c.DrawLine(sideX, topY + 1, sideX, PropHeight - 1, outline);
            c.DrawLine(30, topY + (hasN ? 0 : eastSideW - 1), 30, PropHeight - 1, outline);
            c.DrawLine(31, topY + (hasN ? 0 : eastSideW - 1), 31, PropHeight - 1, outline);
        }

        // 4. Pilares de quina (quoins) nas extremidades expostas de StoneWall/WoodWall
        if (!hasN && !hasW && kind is ConnectedWallKind.StoneWall or ConnectedWallKind.WoodWall)
        {
            c.FillRect(2, topY + 2, 4, 4, new Color(rimLight.R, rimLight.G, rimLight.B, (byte)90));
        }

        if (!hasN)
        {
            c.DrawLine(0, topY, frontW - 1, topY, outline);
            c.DrawLine(0, topY + 1, frontW - 1, topY + 1, outline);
            c.DrawLine(0, topY + 2, frontW - 1, topY + 2, rimLight);
        }
        if (!hasW)
        {
            c.DrawLine(0, topY, 0, PropHeight - 1, outline);
            c.DrawLine(1, topY, 1, PropHeight - 1, outline);
            c.DrawLine(2, topY + 2, 2, PropHeight - 3, rimLight);
        }

        return true;
    }

    // =========================================================================
    // ESTRADAS, PONTES & TRILHOS CONECTADOS (16 MÁSCARAS) COM TEXTURA REAL OTSP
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
            {
                if (!pack.TryComposeItem(full ? 351 : 152, out var w, out var h, out var rgba))
                    return false;

                // Borda orgânica pixelada (100% consistente com todas as transições de terreno!) + pedrinhas soltas na beirada
                for (var y = 0; y < TileSize; y++)
                {
                    for (var x = 0; x < TileSize; x++)
                    {
                        var jitterN = !hasN ? ((TibiaPixelCanvas.PixelHash(x / 2, mask, 501) % 3) - 1) : 0;
                        var jitterS = !hasS ? ((TibiaPixelCanvas.PixelHash(x / 2, mask, 509) % 3) - 1) : 0;
                        var jitterW = !hasW ? ((TibiaPixelCanvas.PixelHash(y / 2, mask, 521) % 3) - 1) : 0;
                        var jitterE = !hasE ? ((TibiaPixelCanvas.PixelHash(y / 2, mask, 541) % 3) - 1) : 0;

                        var minY = !hasN ? (3 + jitterN) : 0;
                        var maxY = !hasS ? (28 + jitterS) : 31;
                        var minX = !hasW ? (3 + jitterW) : 0;
                        var maxX = !hasE ? (28 + jitterE) : 31;

                        var inside = x >= minX && x <= maxX && y >= minY && y <= maxY;
                        if (inside)
                        {
                            // Cantos externos arredondados/pixelados quando 2 lados são livres
                            if (!hasN && !hasW && x < 8 && y < 8 && ((8 - x) + (8 - y) > 9)) inside = false;
                            if (!hasN && !hasE && x > 23 && y < 8 && ((x - 23) + (8 - y) > 9)) inside = false;
                            if (!hasS && !hasW && x < 8 && y > 23 && ((8 - x) + (y - 23) > 9)) inside = false;
                            if (!hasS && !hasE && x > 23 && y > 23 && ((x - 23) + (y - 23) > 9)) inside = false;
                        }

                        // Pedrinhas isoladas de 1px na borda natural da estrada
                        if (!inside && x >= minX - 1 && x <= maxX + 1 && y >= minY - 1 && y <= maxY + 1)
                        {
                            if ((TibiaPixelCanvas.PixelHash(x, y, 811 + mask) % 6) == 0)
                                inside = true;
                        }

                        if (!inside)
                            continue;

                        var idx = (y * w + x) * 4;
                        if (rgba[idx + 3] > 0)
                            c.SetPixel(x, y, new Color(rgba[idx], rgba[idx + 1], rgba[idx + 2], (byte)255));
                    }
                }
                return true;
            }

            case ConnectedGroundKind.Bridge:
            {
                var horiz = (hasW || hasE) && !(hasN || hasS);
                var plankId = full ? 356 : (horiz ? 172 : 171);
                if (!pack.TryComposeItem(plankId, out var w, out var h, out var rgba))
                    return false;
                // Ponte de tábuas com extremidades levemente chanfradas/pixeladas para conexão natural com margens e água
                for (var y = 0; y < TileSize; y++)
                {
                    for (var x = 0; x < TileSize; x++)
                    {
                        var notch = (TibiaPixelCanvas.PixelHash(x / 2, y / 2, 613 + mask) & 1);
                        if (!hasN && y < notch) continue;
                        if (!hasS && y > 31 - notch) continue;
                        if (!hasW && !horiz && x < notch) continue;
                        if (!hasE && !horiz && x > 31 - notch) continue;
                        var idx = (y * w + x) * 4;
                        if (rgba[idx + 3] > 0)
                            c.SetPixel(x, y, new Color(rgba[idx], rgba[idx + 1], rgba[idx + 2], (byte)255));
                    }
                }
                var rail = new Color(96, 60, 32);
                var railHi = new Color(152, 102, 56);
                if (!hasN) { c.FillRect(0, 1, 32, 3, rail); c.DrawLine(0, 1, 31, 1, railHi); }
                if (!hasS) { c.FillRect(0, 28, 32, 3, rail); c.DrawLine(0, 28, 31, 28, railHi); }
                if (!hasW && !horiz) { c.FillRect(1, 0, 3, 32, rail); }
                if (!hasE && !horiz) { c.FillRect(28, 0, 3, 32, rail); }
                return true;
            }

            case ConnectedGroundKind.MineRail:
            {
                var railId = (hasW || hasE) && !(hasN || hasS) ? 1213 :
                             (hasN || hasS) && !(hasW || hasE) ? 1214 : 1215;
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
    // ÁRVORES & MONTANHAS GIGANTES 2×2 (64×96) — SEMPRE O MESMO ITEMID ESTÁVEL!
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
            c.BlitRgbaFitted(omRgba, omw, omh, 0, 12, GiantPropWidth, GiantPropHeight - 14, alignBottom: true, maxScale: 1.45f);
            ApplyPixelWindSway(c, f, lockedBottomRows: 16, maxShiftX: 2, clothRipple: false, wholeFoliageBreathe: true);
            var glowA = f switch { 1 => 68, 2 => 104, 3 => 68, _ => 36 };
            c.FillCircle(32, 46, 18f, new Color(142, 248, 232, glowA));
            return true;
        }

        var (itemId, tint, tintStr) = kind switch
        {
            GiantPropKind.GiantTreeOak => (full ? 3614 : 1506, (Color?)null, 0f),
            GiantPropKind.GiantTreeCherry => (full ? 3620 : 1530, full ? new Color(255, 168, 212) : (Color?)null, full ? 0.34f : 0f),
            GiantPropKind.GiantTreePine => (full ? 3622 : 1508, (Color?)null, 0f),
            GiantPropKind.GiantTreeSwamp => (full ? 3626 : 1533, (Color?)null, 0f),
            GiantPropKind.GiantTreeMushroom => (1586, (Color?)null, 0f),
            GiantPropKind.GiantMountain => (full ? 3608 : 940, (Color?)null, 0f),
            GiantPropKind.GiantVolcanicMountain => (full ? 3608 : 974, new Color(224, 96, 62), 0.34f),
            _ => (0, (Color?)null, 0f)
        };

        if (itemId == 0 || !pack.TryComposeItem(itemId, out var w, out var h, out var rgba))
            return false;

        c.BlitRgbaFitted(rgba, w, h, 0, 12, GiantPropWidth, GiantPropHeight - 14, alignBottom: true, tint: tint, tintStrength: tintStr, maxScale: 1.5f);

        // Animação viva em 4 quadros para Árvores Ancestrais 2×2 (vento orgânico em toda a copa + pétalas/esporos) e Vulcões!
        if (kind is GiantPropKind.GiantTreeOak or GiantPropKind.GiantTreeCherry or GiantPropKind.GiantTreePine or GiantPropKind.GiantTreeSwamp or GiantPropKind.GiantTreeMushroom)
        {
            ApplyPixelWindSway(c, f, lockedBottomRows: 16, maxShiftX: 2, clothRipple: false, wholeFoliageBreathe: true);
            if (kind == GiantPropKind.GiantTreeCherry)
            {
                c.BlendPixel(18 + (f * 4), 26 + (f * 6), new Color(255, 186, 220, 235));
                c.BlendPixel(44 - (f * 3), 34 + ((f + 2) % 4) * 5, new Color(255, 208, 234, 220));
            }
            else if (kind == GiantPropKind.GiantTreeMushroom)
            {
                var glowA = f switch { 1 => 68, 2 => 104, 3 => 68, _ => 36 };
                c.FillCircle(32, 46, 18f, new Color(142, 248, 232, glowA));
                c.BlendPixel(22 + f * 3, 30 - (f & 1) * 3, new Color(188, 255, 248, 235));
                c.BlendPixel(42 - f * 2, 34 - ((f + 1) & 1) * 3, new Color(188, 255, 248, 225));
            }
        }
        else if (kind == GiantPropKind.GiantVolcanicMountain)
        {
            var glowA = f switch { 1 => 96, 2 => 145, 3 => 96, _ => 62 };
            c.FillCircle(32, 24, 11f, new Color(255, 118, 32, glowA));
            c.FillEllipse(32 + (f == 1 ? -1 : f == 3 ? 1 : 0), 19 - (f & 1), 5f, 3f, new Color(255, 198, 68, 175));
            c.BlendPixel(29 + (f % 4), 10 - (f * 2), new Color(164, 152, 168, 155));
            c.BlendPixel(35 - (f % 3), 7 - ((f + 1) % 3) * 2, new Color(142, 134, 148, 120));
        }

        return true;
    }

    private static void PaintCleanTibiaStairsUp(TibiaPixelCanvas c)
    {
        // Escada de madeira/pedra 3/4 limpa estilo Tibia (cabe 100% em 32×32 com degraus claros e corrimãos!)
        var frameDark = new Color(56, 36, 22);
        var woodLit = new Color(172, 122, 72);
        var woodMid = new Color(132, 88, 48);
        var woodDark = new Color(86, 54, 28);
        var railHi = new Color(196, 148, 92);

        // Fundo de vão de escada + 5 degraus subindo do sul para o norte
        c.FillRect(4, 3, 24, 27, new Color(34, 24, 18, 210));
        for (var step = 0; step < 5; step++)
        {
            var sy = 4 + step * 5;
            c.FillRect(6, sy, 20, 3, woodLit);
            c.FillRect(6, sy + 2, 20, 1, woodMid);
            c.FillRect(6, sy + 3, 20, 2, woodDark);
            c.DrawLine(6, sy, 25, sy, railHi);
        }
        // Corrimãos laterais 3/4
        c.FillRect(4, 3, 3, 27, woodMid);
        c.DrawLine(4, 3, 4, 29, railHi);
        c.DrawLine(6, 3, 6, 29, frameDark);
        c.FillRect(25, 3, 3, 27, woodMid);
        c.DrawLine(25, 3, 25, 29, railHi);
        c.DrawLine(27, 3, 27, 29, frameDark);
        c.AddOutlineInRect(3, 2, 26, 29, new Color(22, 16, 14));
    }

    private static void PaintMonumentalCityFountain(TibiaPixelCanvas c, int f)
    {
        // Fonte Monumental da Cidade estilo Tibia:
        // 1) Nível mais baixo: ampla bacia octogonal/oval de pedra cheia de água azul-turquesa com ondas animadas!
        var stoneHi = new Color(198, 194, 184);
        var stoneMid = new Color(142, 138, 132);
        var stoneDark = new Color(86, 84, 82);
        var stoneDeep = new Color(46, 46, 50);
        var waterDeep = new Color(28, 108, 174);
        var waterMid = new Color(56, 162, 218);
        var waterLit = new Color(128, 224, 252);
        var foam = new Color(232, 250, 255);

        // Base de pedra larga ocupando toda a largura inferior (y = 26..46)
        c.FillEllipseShaded(16, 38, 15.2f, 8.2f, stoneMid, stoneDark, stoneDeep, PixelMaterial.Stone);
        c.FillEllipseShaded(16, 35, 15.0f, 7.6f, stoneHi, stoneMid, stoneDark, PixelMaterial.Stone);

        // Grande espelho d'água azul-turquesa no nível mais baixo (y = 29..41)
        c.FillEllipseShaded(16, 35, 12.6f, 5.8f, waterLit, waterMid, waterDeep, PixelMaterial.Slime);

        // Ondas concêntricas animadas e espuma onde os jatos caem na bacia inferior!
        var rippleR = 5.5f + (f * 1.6f);
        var rippleRy = rippleR * 0.44f;
        for (var a = 0; a < 24; a++)
        {
            var ang = a * (MathF.PI * 2f / 24f);
            var rx = (int)MathF.Round(16 + MathF.Cos(ang) * rippleR);
            var ry = (int)MathF.Round(35 + MathF.Sin(ang) * rippleRy);
            if (rx >= 4 && rx <= 27 && ry >= 30 && ry <= 40)
                c.BlendPixel(rx, ry, new Color(196, 244, 255, f == 3 ? 120 : 185));
        }
        // Espuma nas quedas d'água esquerda e direita
        c.FillEllipse(9, 35 + (f & 1), 2.4f, 1.3f, new Color(foam.R, foam.G, foam.B, (byte)215));
        c.FillEllipse(23, 35 + ((f + 1) & 1), 2.4f, 1.3f, new Color(foam.R, foam.G, foam.B, (byte)215));

        // 2) Pedestal central esculpido + segunda bacia intermediária (y = 18..34)
        c.FillRectShaded(13, 24, 6, 11, stoneHi, stoneMid, stoneDark, material: PixelMaterial.Stone);
        c.FillEllipseShaded(16, 23, 7.8f, 3.6f, stoneHi, stoneMid, stoneDark, PixelMaterial.Stone);
        c.FillEllipseShaded(16, 22, 6.0f, 2.4f, waterLit, waterMid, waterDeep, PixelMaterial.Slime);

        // Cortinas de água caindo da bacia intermediária para a grande bacia inferior!
        var dropShift = f % 2;
        for (var y = 23; y <= 35; y++)
        {
            var bright = ((y + f) % 3) == 0;
            var col = bright ? foam : waterLit;
            c.BlendPixel(10 - (y > 30 ? 1 : 0), y, new Color(col.R, col.G, col.B, (byte)220));
            c.BlendPixel(11, y, new Color(waterMid.R, waterMid.G, waterMid.B, (byte)175));
            c.BlendPixel(21, y, new Color(waterMid.R, waterMid.G, waterMid.B, (byte)175));
            c.BlendPixel(22 + (y > 30 ? 1 : 0), y, new Color(col.R, col.G, col.B, (byte)220));
        }

        // 3) Coluna superior + bico ornamental lançando jatos de água no topo (y = 4..21)
        c.FillRectShaded(14, 12, 4, 10, stoneHi, stoneMid, stoneDark, material: PixelMaterial.Stone);
        c.FillCircleShaded(16, 11, 3.2f, stoneHi, stoneMid, stoneDark, PixelMaterial.Stone);

        // Arcos animados de jato d'água no topo da fonte
        var arcH = 4 + dropShift;
        c.DrawLine(16, 9, 13, 6 + dropShift, foam);
        c.DrawLine(13, 6 + dropShift, 11, 14 + dropShift, waterLit);
        c.DrawLine(16, 9, 19, 6 + ((f + 1) & 1), foam);
        c.DrawLine(19, 6 + ((f + 1) & 1), 21, 14 + ((f + 1) & 1), waterLit);
        c.BlendPixel(16, arcH, foam);
        c.BlendPixel(15 + (f & 1), arcH + 1, waterLit);

        c.AddSelectiveOutlineInRect(0, 3, 32, 44, new Color(22, 24, 30));
    }

    private static bool PaintAnimatedTreeProp(
        TibiaPixelCanvas c,
        OtspSpritePack pack,
        int itemId,
        int f,
        int biomeFx,
        int maxSwayX = 2,
        int yOff = 0,
        int targetH = 47)
    {
        if (!BlitOtspPropItem(c, pack, itemId, 0, yOff, 32, targetH))
            return false;

        // Trava apenas o tronco/raízes na base (8px) e anima TODA a copa organicamente sem corte!
        ApplyPixelWindSway(c, f, lockedBottomRows: 8, maxShiftX: maxSwayX, clothRipple: false, wholeFoliageBreathe: true);

        if (biomeFx == 1) // Cerejeira: pétalas caindo
        {
            c.BlendPixel(9 + f * 3, 18 + f * 4, new Color(255, 188, 224, 235));
            c.BlendPixel(23 - f * 2, 24 + ((f + 2) & 3) * 3, new Color(255, 212, 238, 220));
        }
        else if (biomeFx == 2) // Pinheiro: cintilação sutil de neve
        {
            if (f is 1 or 3)
                c.BlendPixel(13 + (f * 2), 14 + (f & 1) * 4, new Color(242, 250, 255, 215));
        }
        else if (biomeFx == 3) // Cogumelo gigante: bioluminescência pulsante
        {
            var glowA = f switch { 1 => 56, 2 => 88, 3 => 56, _ => 28 };
            c.FillCircle(16, 24, 10f, new Color(148, 250, 236, glowA));
            c.BlendPixel(11 + f * 2, 17 - (f & 1) * 2, new Color(192, 255, 246, 230));
        }

        return true;
    }

    /// <summary>
    /// Aplica animação orgânica pixel-art de balanço ao vento em 4 quadros (0=neutro, 1=leste, 2=respiro/folhagem, 3=oeste):
    /// anima a planta/copa INTEIRA com curvatura contínua suave desde logo acima das raízes (sem partir a sprite no meio!).
    /// </summary>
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
                    // Curva suave contínua (pow 0.72) que move corpo médio + superior da planta juntos,
                    // evitando o defeito de apenas o topo deslizar enquanto o meio fica travado!
                    var curve = MathF.Pow(hNorm, 0.72f);
                    if (f == 1)
                        shiftX = (int)MathF.Round(curve * maxShiftX);
                    else if (f == 3)
                        shiftX = -(int)MathF.Round(curve * maxShiftX);
                    else if (f == 2)
                    {
                        // Quadro 2: respiro orgânico da folhagem inteira (sutil acomodação vertical + leve brisa)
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
