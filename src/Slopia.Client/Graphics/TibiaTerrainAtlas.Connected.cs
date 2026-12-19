using Microsoft.Xna.Framework;
using Slopia.Core.Models;

namespace Slopia.Client.Graphics;

/// <summary>
/// Auto-tiling conectado de 16 máscaras (N=1, E=2, S=4, W=8) para muros, cercas, estradas, pontes e trilhos
/// + Sprites naturais colossais multi-tile 2×2 (64×96 px: Árvores Ancestrais Gigantes & Montanhas Colossais)
/// + Árvores de Pântano exclusivas com musgo pendente e detalhamento estilo Tibia!
/// </summary>
public sealed partial class TibiaTerrainAtlas
{
    public const int MaskN = 1;
    public const int MaskE = 2;
    public const int MaskS = 4;
    public const int MaskW = 8;

    public static bool TryGetConnectedWallKind(TileType tile, out ConnectedWallKind kind)
    {
        switch (tile)
        {
            case TileType.StoneWall: kind = ConnectedWallKind.StoneWall; return true;
            case TileType.WoodWall: kind = ConnectedWallKind.WoodWall; return true;
            case TileType.CaveWall: kind = ConnectedWallKind.CaveWall; return true;
            case TileType.Palisade: kind = ConnectedWallKind.Palisade; return true;
            case TileType.Cliff: kind = ConnectedWallKind.Cliff; return true;
            default: kind = default; return false;
        }
    }

    public static bool TryGetConnectedGroundKind(TileType tile, out ConnectedGroundKind kind)
    {
        // Estradas (Road) agora usam piso contínuo + transições orgânicas pixeladas 12-peças universais
        // para fundir suavemente com TownFloor, Grass, Sand, Snow, Swamp, Bridge e TODOS os demais terrenos!
        switch (tile)
        {
            case TileType.Bridge: kind = ConnectedGroundKind.Bridge; return true;
            case TileType.MineRail: kind = ConnectedGroundKind.MineRail; return true;
            default: kind = default; return false;
        }
    }

    public static bool DoWallsConnect(TileType self, TileType neighbor) => self switch
    {
        TileType.StoneWall => neighbor is TileType.StoneWall or TileType.Door or TileType.WoodWall,
        TileType.WoodWall => neighbor is TileType.WoodWall or TileType.Door or TileType.StoneWall,
        TileType.CaveWall => neighbor is TileType.CaveWall or TileType.Cliff or TileType.Mountain,
        TileType.Palisade => neighbor is TileType.Palisade or TileType.Door or TileType.WoodWall,
        TileType.Cliff => neighbor is TileType.Cliff or TileType.Mountain or TileType.CaveWall,
        _ => false
    };

    public static bool DoGroundsConnect(TileType self, TileType neighbor) => self switch
    {
        TileType.Road => neighbor is TileType.Road or TileType.TownFloor or TileType.Bridge or TileType.Door or TileType.HouseFloor or TileType.RuinsFloor or TileType.StairsUp or TileType.StairsDown,
        TileType.Bridge => neighbor is TileType.Bridge or TileType.Road or TileType.TownFloor or TileType.Dock or TileType.RuinsFloor or TileType.HouseFloor,
        TileType.MineRail => neighbor is TileType.MineRail,
        _ => false
    };

    public static GiantPropKind PickGiantTreeForBiome(BiomeType biome) => biome switch
    {
        BiomeType.CherryBlossom => GiantPropKind.GiantTreeCherry,
        BiomeType.Tundra or BiomeType.FrozenPeaks => GiantPropKind.GiantTreePine,
        BiomeType.Swamp => GiantPropKind.GiantTreeSwamp,
        BiomeType.MushroomGrove => GiantPropKind.GiantTreeMushroom,
        _ => GiantPropKind.GiantTreeOak
    };

    public static GiantPropKind PickGiantMountainForBiome(BiomeType biome) => biome switch
    {
        BiomeType.Volcano or BiomeType.Ashlands or BiomeType.CorruptedAbyss => GiantPropKind.GiantVolcanicMountain,
        _ => GiantPropKind.GiantMountain
    };

    public Rectangle GetConnectedWallSourceRect(ConnectedWallKind kind, int mask)
    {
        var row = _connectedWallRows.TryGetValue(kind, out var r) ? r : 0;
        var col = Math.Clamp(mask, 0, 15);
        return new Rectangle(col * HdPropWidth, row * HdPropHeight, HdPropWidth, HdPropHeight);
    }

    public Rectangle GetConnectedGroundSourceRect(ConnectedGroundKind kind, int mask)
    {
        var row = _connectedGroundRows.TryGetValue(kind, out var r) ? r : 0;
        var col = Math.Clamp(mask, 0, 15);
        return new Rectangle(col * HdTileSize, row * HdTileSize, HdTileSize, HdTileSize);
    }

    public Rectangle GetGiantPropSourceRect(GiantPropKind kind, int frame)
    {
        var row = _giantPropRows.TryGetValue(kind, out var r) ? r : 0;
        var col = ((frame % FramesPerTile) + FramesPerTile) % FramesPerTile;
        return new Rectangle(col * HdGiantPropWidth, row * HdGiantPropHeight, HdGiantPropWidth, HdGiantPropHeight);
    }

    // =========================================================================
    // 1. MUROS & CERCAS CONECTADOS (16 MÁSCARAS N/E/S/W — ZERO BLOCOS SOLTOS!)
    // =========================================================================
    private TibiaPixelCanvas BuildConnectedWallsAtlas()
    {
        var kinds = Enum.GetValues<ConnectedWallKind>();
        var atlas = new TibiaPixelCanvas(16 * PropWidth, kinds.Length * PropHeight);

        for (var row = 0; row < kinds.Length; row++)
        {
            var kind = kinds[row];
            _connectedWallRows[kind] = row;
            for (var mask = 0; mask < 16; mask++)
            {
                var cell = new TibiaPixelCanvas(PropWidth, PropHeight);
                if (!TryPaintOtspConnectedWall(cell, kind, mask))
                {
                    var legacy = new TibiaPixelCanvas(32, 48);
                    PaintConnectedWallFallback(legacy, kind, mask);
                    cell.BlitFrom(legacy, 32, 16);
                }
                atlas.BlitFrom(cell, mask * PropWidth, row * PropHeight);
            }
        }

        return atlas;
    }

    private static void PaintConnectedWallFallback(TibiaPixelCanvas c, ConnectedWallKind kind, int mask)
    {
        var hasN = (mask & MaskN) != 0;
        var hasE = (mask & MaskE) != 0;
        var hasS = (mask & MaskS) != 0;
        var hasW = (mask & MaskW) != 0;
        var outline = new Color(22, 18, 18);

        switch (kind)
        {
            case ConnectedWallKind.StoneWall:
            {
                var topLit = new Color(176, 174, 168);
                var topMid = new Color(152, 150, 144);
                var frontLit = new Color(132, 130, 126);
                var frontMid = new Color(112, 110, 106);
                var frontDark = new Color(76, 74, 72);
                var mortar = new Color(56, 54, 52);

                // Se conectado ao Norte/Sul/Leste/Oeste, estende a alvenaria até a borda sem contorno divisório!
                var topY = hasN ? 0 : 10;
                var topH = hasN ? 22 : 12;
                var frontY = 22;
                var frontH = hasS ? 26 : 25;

                // Topo contínuo de pedra com leve ruído orgânico
                c.FillRectNoisy(0, topY, 32, topH, topMid, 6, 301 + mask);
                // Face frontal contínua tijolada (escondida parcialmente se houver muro imediatamente ao Sul, mas ainda com profundidade 3/4!)
                c.FillRectNoisy(0, frontY, 32, frontH, frontMid, 7, 401 + mask);

                // Fiadas de tijolos perfeitamente alinhadas entre tiles vizinhos!
                for (var y = frontY; y < 47; y += 6)
                {
                    c.DrawLine(0, y, 31, y, mortar);
                    c.DrawLine(0, y + 1, 31, y + 1, frontLit);
                    var off = ((y / 6) & 1) == 0 ? 8 : 16;
                    for (var x = off; x < 32; x += 16)
                    {
                        c.DrawLine(x, y, x, Math.Min(46, y + 5), mortar);
                        if (x + 1 < 32)
                            c.DrawLine(x + 1, y + 1, x + 1, Math.Min(46, y + 4), frontLit);
                    }
                }

                // Realce especular no topo esquerdo (iluminação 3/4 Tibia)
                if (!hasN)
                {
                    c.DrawLine(0, topY, 31, topY, outline);
                    c.DrawLine(0, topY + 1, 31, topY + 1, topLit);
                    // Ameias apenas na borda superior livre
                    c.FillRect(3, topY - 2, 7, 3, topLit);
                    c.FillRect(20, topY - 2, 7, 3, topLit);
                    c.DrawLine(3, topY - 2, 9, topY - 2, outline);
                    c.DrawLine(20, topY - 2, 26, topY - 2, outline);
                }
                if (!hasS)
                {
                    c.DrawLine(0, 47, 31, 47, outline);
                    c.DrawLine(0, 46, 31, 46, frontDark);
                    c.DrawLine(0, frontY - 1, 31, frontY - 1, new Color(192, 190, 184));
                }
                else
                {
                    // Quando há muro ao Sul, une o topo suavemente descendo pelo tile (muro vertical contínuo!)
                    c.FillRectNoisy(4, frontY, 24, 26, topMid, 5, 501 + mask);
                    if (!hasW) c.FillRect(0, frontY, 4, 26, frontLit);
                    if (!hasE) c.FillRect(28, frontY, 4, 26, frontDark);
                }

                // Contornos e sombras laterais SOMENTE nas faces expostas (nunca entre 2 muros conectados!)
                if (!hasW)
                {
                    c.DrawLine(0, topY, 0, 47, outline);
                    c.DrawLine(1, topY + 1, 1, 46, topLit);
                }
                if (!hasE)
                {
                    c.FillRect(29, topY + 1, 2, 47 - topY - 1, frontDark);
                    c.DrawLine(31, topY, 31, 47, outline);
                }
                break;
            }

            case ConnectedWallKind.WoodWall:
            {
                var roofLit = new Color(168, 112, 62);
                var roofMid = new Color(138, 88, 46);
                var beamDark = new Color(76, 46, 22);
                var beamMid = new Color(108, 68, 34);
                var plaster = new Color(212, 196, 166);
                var plasterShade = new Color(184, 166, 136);

                var topY = hasN ? 0 : 12;
                var topH = hasN ? 22 : 10;
                c.FillRectNoisy(0, topY, 32, topH, roofMid, 6, 610 + mask);
                c.FillRectNoisy(0, 22, 32, 25, plaster, 5, 620 + mask);
                c.FillRect(0, 42, 32, 5, plasterShade);

                // Vigas horizontais contínuas de enxaimel ligando toda a fachada da casa!
                c.FillRect(0, 22, 32, 3, beamMid);
                c.DrawLine(0, 22, 31, 22, roofLit);
                c.FillRect(0, 43, 32, 3, beamDark);

                // Vigas diagonais medievais internas
                c.DrawLine(3, 25, 28, 42, beamMid, 2);
                c.DrawLine(28, 25, 3, 42, beamMid, 2);

                if (hasS)
                {
                    // Continuidade vertical do telhado/beiral para muros norte-sul!
                    c.FillRectNoisy(3, 22, 26, 26, roofMid, 6, 630 + mask);
                    for (var py = 24; py < 48; py += 6)
                        c.DrawLine(3, py, 28, py, beamDark);
                }

                if (!hasN)
                {
                    c.DrawLine(0, topY, 31, topY, outline);
                    c.DrawLine(0, topY + 1, 31, topY + 1, roofLit);
                }
                if (!hasS)
                {
                    c.DrawLine(0, 47, 31, 47, outline);
                }
                if (!hasW)
                {
                    c.FillRect(1, topY, 3, 47 - topY, beamMid);
                    c.DrawLine(0, topY, 0, 47, outline);
                }
                if (!hasE)
                {
                    c.FillRect(28, topY, 3, 47 - topY, beamDark);
                    c.DrawLine(31, topY, 31, 47, outline);
                }
                break;
            }

            case ConnectedWallKind.CaveWall:
            {
                var rockLit = new Color(118, 106, 92);
                var rockMid = new Color(84, 74, 64);
                var rockDark = new Color(48, 42, 36);
                var topY = hasN ? 0 : 8;

                c.FillRectNoisy(0, topY, 32, 48 - topY, rockMid, 12, 700 + mask);
                c.FillRectNoisy(hasW ? 0 : 2, topY, 32 - (hasW ? 0 : 2) - (hasE ? 0 : 2), 13, rockLit, 9, 710 + mask);

                // Rachaduras orgânicas na rocha
                c.DrawLine(7, 22, 15, 34, rockDark);
                c.DrawLine(22, 18, 26, 33, rockDark);

                if (!hasN) c.DrawLine(0, topY, 31, topY, outline);
                if (!hasS)
                {
                    c.FillRect(0, 44, 32, 3, rockDark);
                    c.DrawLine(0, 47, 31, 47, outline);
                }
                if (!hasW) c.DrawLine(0, topY, 0, 47, outline);
                if (!hasE)
                {
                    c.FillRect(29, topY, 2, 48 - topY, rockDark);
                    c.DrawLine(31, topY, 31, 47, outline);
                }
                break;
            }

            case ConnectedWallKind.Palisade:
            {
                var logLit = new Color(168, 120, 68);
                var logMid = new Color(128, 86, 46);
                var logDark = new Color(84, 54, 28);
                var rope = new Color(196, 174, 126);

                // Estacas pontiagudas conectadas de ponta a ponta (x=0..31 quando há vizinho E/W!)
                var startX = hasW ? 0 : 2;
                var endX = hasE ? 27 : 25;
                for (var sx = startX; sx <= endX; sx += 6)
                {
                    var yTop = 14 + ((sx / 6) & 1) * 2;
                    c.FillRect(sx, yTop + 4, 5, 44 - (yTop + 4), logMid);
                    c.FillRect(sx, yTop + 4, 2, 44 - (yTop + 4), logLit);
                    c.FillRect(sx + 4, yTop + 4, 1, 44 - (yTop + 4), logDark);
                    c.DrawLine(sx + 2, yTop, sx, yTop + 4, logLit, 2);
                    c.DrawLine(sx + 2, yTop, sx + 4, yTop + 4, logDark);
                }

                // Se conectado ao Norte/Sul, adiciona estacas laterais contínuas!
                if (hasN || hasS)
                {
                    var y0 = hasN ? 0 : 18;
                    var y1 = hasS ? 47 : 44;
                    c.FillRect(12, y0, 8, y1 - y0, logMid);
                    c.FillRect(12, y0, 3, y1 - y0, logLit);
                    c.FillRect(18, y0, 2, y1 - y0, logDark);
                }

                // Travessas horizontais contínuas ligando toda a paliçada!
                var beamStart = hasW ? 0 : 2;
                var beamLen = (hasE ? 32 : 30) - beamStart;
                c.FillRect(beamStart, 26, beamLen, 3, logDark);
                c.DrawLine(beamStart, 26, beamStart + beamLen - 1, 26, logLit);
                c.FillRect(beamStart, 38, beamLen, 3, logDark);
                c.DrawLine(beamStart, 38, beamStart + beamLen - 1, 38, rope);
                c.AddOutlineInRect(0, 10, 32, 38, outline);
                break;
            }

            case ConnectedWallKind.Cliff:
            {
                var topLit = new Color(152, 138, 114);
                var faceMid = new Color(98, 86, 70);
                var faceDark = new Color(60, 52, 42);
                var topY = hasN ? 0 : 8;

                c.FillRectNoisy(0, topY, 32, 14, topLit, 8, 810 + mask);
                c.FillRectNoisy(0, topY + 14, 32, 48 - (topY + 14), faceMid, 10, 820 + mask);
                for (var x = 4; x < 30; x += 6)
                    c.DrawLine(x, topY + 14, x - 2, 46, faceDark);
                if (!hasN) c.DrawLine(0, topY, 31, topY, outline);
                if (!hasS) c.DrawLine(0, 47, 31, 47, outline);
                if (!hasW) c.DrawLine(0, topY, 0, 47, outline);
                if (!hasE) c.DrawLine(31, topY, 31, 47, outline);
                break;
            }
        }
    }

    // =========================================================================
    // 2. ESTRADAS, PONTES & TRILHOS CONECTADOS (LIGAÇÃO PERFEITA CIDADE <-> ESTRADA!)
    // =========================================================================
    private TibiaPixelCanvas BuildConnectedGroundAtlas()
    {
        var kinds = Enum.GetValues<ConnectedGroundKind>();
        var atlas = new TibiaPixelCanvas(16 * TileSize, kinds.Length * TileSize);

        for (var row = 0; row < kinds.Length; row++)
        {
            var kind = kinds[row];
            _connectedGroundRows[kind] = row;
            for (var mask = 0; mask < 16; mask++)
            {
                var cell = new TibiaPixelCanvas(TileSize, TileSize);
                PaintConnectedGround(cell, kind, mask);
                atlas.BlitFrom(cell, mask * TileSize, row * TileSize);
            }
        }

        return atlas;
    }

    private static void PaintConnectedGround(TibiaPixelCanvas c, ConnectedGroundKind kind, int mask)
    {
        if (TryPaintOtspConnectedGround(c, kind, mask))
            return;

        var hasN = (mask & MaskN) != 0;
        var hasE = (mask & MaskE) != 0;
        var hasS = (mask & MaskS) != 0;
        var hasW = (mask & MaskW) != 0;

        switch (kind)
        {
            case ConnectedGroundKind.Road:
            {
                // Estrada de terra batida e pedrinhas estilo Tibia COM QUINAS ARREDONDADAS TRANSPARENTES
                // para assentar naturalmente sobre o piso real do bioma por baixo (grama, areia, neve)!
                var seed = 1400 + (mask * 37);
                var baseMid = new Color(156, 124, 84);
                var baseLit = new Color(184, 154, 108);
                var baseDark = new Color(118, 92, 60);
                var pebbleLit = new Color(196, 186, 166);
                var pebbleDark = new Color(92, 76, 54);

                for (var y = 0; y < 32; y++)
                {
                    for (var x = 0; x < 32; x++)
                    {
                        // Calcula distância orgânica até a borda onde NÃO há estrada conectada (cantos suaves arredondados!)
                        var edgeInset = 0f;
                        if (!hasN && y < 5) edgeInset = MathF.Max(edgeInset, (5 - y) / 5f);
                        if (!hasS && y > 26) edgeInset = MathF.Max(edgeInset, (y - 26) / 5f);
                        if (!hasW && x < 5) edgeInset = MathF.Max(edgeInset, (5 - x) / 5f);
                        if (!hasE && x > 26) edgeInset = MathF.Max(edgeInset, (x - 26) / 5f);

                        // Quinas externas arredondadas (ex.: !hasN && !hasW cria curva suave em vez de canto 90°!)
                        if (!hasN && !hasW && x < 10 && y < 10)
                        {
                            var d = MathF.Sqrt((10 - x) * (10 - x) + (10 - y) * (10 - y)) / 10f;
                            if (d > 0.72f) edgeInset = MathF.Max(edgeInset, (d - 0.72f) * 3.2f);
                        }
                        if (!hasN && !hasE && x > 21 && y < 10)
                        {
                            var d = MathF.Sqrt((x - 21) * (x - 21) + (10 - y) * (10 - y)) / 10f;
                            if (d > 0.72f) edgeInset = MathF.Max(edgeInset, (d - 0.72f) * 3.2f);
                        }
                        if (!hasS && !hasW && x < 10 && y > 21)
                        {
                            var d = MathF.Sqrt((10 - x) * (10 - x) + (y - 21) * (y - 21)) / 10f;
                            if (d > 0.72f) edgeInset = MathF.Max(edgeInset, (d - 0.72f) * 3.2f);
                        }
                        if (!hasS && !hasE && x > 21 && y > 21)
                        {
                            var d = MathF.Sqrt((x - 21) * (x - 21) + (y - 21) * (y - 21)) / 10f;
                            if (d > 0.72f) edgeInset = MathF.Max(edgeInset, (d - 0.72f) * 3.2f);
                        }

                        var organic = ((TibiaPixelCanvas.PixelHash(x / 2, y / 2, seed + 13) % 100) / 100f) * 0.42f;
                        if (edgeInset > 0.52f + organic * 0.55f)
                            continue; // Deixa transparente para o piso do bioma aparecer nas quinas/bordas!

                        var n = (TibiaPixelCanvas.PixelHash(x, y, seed) % 19) - 9;
                        var isCurb = edgeInset > 0.24f;
                        var col = isCurb
                            ? TibiaPixelCanvas.AdjustBrightness(baseDark, n)
                            : TibiaPixelCanvas.AdjustBrightness(baseMid, n);
                        c.SetPixel(x, y, col);
                    }
                }

                // Pedrinhas chanfradas e micro-textura de cascalho
                for (var i = 0; i < 24; i++)
                {
                    var rx = TibiaPixelCanvas.PixelHash(i, 3, seed) % 24 + 4;
                    var ry = TibiaPixelCanvas.PixelHash(i, 4, seed) % 24 + 4;
                    if (c.GetPixel(rx, ry).A == 0) continue;
                    c.SetPixel(rx, ry, (i & 1) == 0 ? baseLit : baseDark);
                    if (i % 4 == 0)
                    {
                        c.SetPixel(rx, ry, pebbleLit);
                        c.SetPixel(rx + 1, ry + 1, pebbleDark);
                    }
                }

                // Sulcos suaves de carroça com luz/sombra na direção da estrada
                if (hasW || hasE)
                {
                    var x0 = hasW ? 0 : 8;
                    var x1 = hasE ? 31 : 23;
                    c.DrawLine(x0, 10, x1, 10, new Color(116, 88, 56, 155));
                    c.DrawLine(x0, 11, x1, 11, new Color(188, 160, 118, 90));
                    c.DrawLine(x0, 21, x1, 21, new Color(116, 88, 56, 155));
                    c.DrawLine(x0, 22, x1, 22, new Color(188, 160, 118, 90));
                }
                if (hasN || hasS)
                {
                    var y0 = hasN ? 0 : 8;
                    var y1 = hasS ? 31 : 23;
                    c.DrawLine(10, y0, 10, y1, new Color(116, 88, 56, 155));
                    c.DrawLine(11, y0, 11, y1, new Color(188, 160, 118, 90));
                    c.DrawLine(21, y0, 21, y1, new Color(116, 88, 56, 155));
                    c.DrawLine(22, y0, 22, y1, new Color(188, 160, 118, 90));
                }
                break;
            }

            case ConnectedGroundKind.Bridge:
            {
                var horizontal = (hasE || hasW) && !(hasN && hasS && !hasE && !hasW);
                c.FillRectNoisy(0, 0, 32, 32, new Color(148, 104, 58), 6, 1600);
                // Passo de 8px (divisor exato de 32) => tábuas emendam perfeitamente sem costura entre tiles de ponte!
                if (horizontal)
                {
                    for (var x = 0; x < 32; x += 8)
                    {
                        c.DrawLine(x, 0, x, 31, new Color(82, 52, 26));
                        c.DrawLine(x + 1, 0, x + 1, 31, new Color(178, 130, 78));
                    }
                }
                else
                {
                    for (var y = 0; y < 32; y += 8)
                    {
                        c.DrawLine(0, y, 31, y, new Color(82, 52, 26));
                        c.DrawLine(0, y + 1, 31, y + 1, new Color(178, 130, 78));
                    }
                }

                // Corrimão de madeira APENAS nas bordas sem ligação para estrada/ponte!
                var railLit = new Color(186, 140, 88);
                var railMid = new Color(108, 72, 38);
                var railDark = new Color(56, 34, 16);
                if (!hasN) { c.FillRect(0, 0, 32, 3, railMid); c.DrawLine(0, 0, 31, 0, railLit); }
                if (!hasS) { c.FillRect(0, 29, 32, 3, railMid); c.DrawLine(0, 31, 31, 31, railDark); }
                if (!hasW) { c.FillRect(0, 0, 3, 32, railMid); c.DrawLine(0, 0, 0, 31, railLit); }
                if (!hasE) { c.FillRect(29, 0, 3, 32, railMid); c.DrawLine(31, 0, 31, 31, railDark); }
                break;
            }

            case ConnectedGroundKind.MineRail:
            {
                // Fundo transparente — o piso real ao redor (CaveFloor, Grass, etc.) é desenhado por baixo!
                var tieCol = new Color(112, 76, 42);
                var railMid = new Color(176, 186, 198);
                var railHi = new Color(228, 238, 248);

                var drawVert = hasN || hasS || (!hasE && !hasW);
                var drawHoriz = hasE || hasW;

                if (drawVert)
                {
                    var y0 = hasN ? 0 : 8;
                    var y1 = hasS ? 31 : 23;
                    for (var y = y0 + 2; y <= y1; y += 8)
                        c.FillRect(6, y, 20, 2, tieCol);
                    c.FillRect(9, y0, 2, y1 - y0 + 1, railMid);
                    c.FillRect(21, y0, 2, y1 - y0 + 1, railMid);
                    c.DrawLine(9, y0, 9, y1, railHi);
                    c.DrawLine(21, y0, 21, y1, railHi);
                }
                if (drawHoriz)
                {
                    var x0 = hasW ? 0 : 8;
                    var x1 = hasE ? 31 : 23;
                    for (var x = x0 + 2; x <= x1; x += 6)
                        c.FillRect(x, 6, 2, 20, tieCol);
                    c.FillRect(x0, 9, x1 - x0 + 1, 2, railMid);
                    c.FillRect(x0, 21, x1 - x0 + 1, 2, railMid);
                    c.DrawLine(x0, 9, x1, 9, railHi);
                    c.DrawLine(x0, 21, x1, 21, railHi);
                }
                break;
            }
        }
    }

    // =========================================================================
    // 3. ÁRVORE DE PÂNTANO EXCLUSIVA (DISTINTA DA FLORESTA & DO VULCÃO!)
    // =========================================================================
    private static void PaintSwampTree(TibiaPixelCanvas c, int f)
    {
        var sway = f == 1 ? 1 : (f == 3 ? -1 : 0);
        var barkLit = new Color(96, 86, 62);
        var barkMid = new Color(68, 60, 44);
        var barkDark = new Color(42, 38, 28);
        var mossLit = new Color(112, 152, 72);
        var mossMid = new Color(72, 108, 52);
        var mossDark = new Color(42, 68, 36);

        // Tronco retorcido de cipreste pantanoso com raízes submersas largas!
        c.FillCapsuleShaded(16, 42, 15, 22, 4.2f, barkLit, barkMid, barkDark);
        c.DrawLine(13, 41, 7, 45, barkLit, 2);
        c.DrawLine(19, 41, 25, 45, barkDark, 2);
        c.DrawLine(16, 42, 15, 46, barkMid, 2);
        // Galhos tortuosos
        c.DrawLine(15, 25, 7, 17, barkMid, 2);
        c.DrawLine(16, 24, 24, 16, barkDark, 2);

        // Copa musgosa escura + cipós pendentes balançando!
        c.FillEllipseShaded(16 + sway, 16, 12f, 7.5f, mossLit, mossMid, mossDark);
        c.FillEllipseShaded(9 + sway, 20, 7f, 5f, mossLit, mossMid, mossDark);
        c.FillEllipseShaded(23 + sway, 20, 7f, 5f, mossLit, mossMid, mossDark);

        // Cipós de musgo pendurados (característica visual inconfundível do Pântano!)
        int[] vineXs = [6, 11, 20, 26];
        for (var i = 0; i < vineXs.Length; i++)
        {
            var vx = vineXs[i] + sway;
            var len = 7 + ((i + f) % 4);
            c.DrawLine(vx, 22, vx + ((i & 1) == 0 ? -1 : 1), 22 + len, i % 2 == 0 ? mossLit : mossMid);
        }

        c.AddOutlineInRect(1, 5, 30, 42, new Color(20, 28, 18));
    }

    // =========================================================================
    // 4. SPRITES NATURAIS MULTI-TILE 2×2 (64×96 PX: ÁRVORES & MONTANHAS GIGANTES!)
    // =========================================================================
    private TibiaPixelCanvas BuildGiantPropsAtlas()
    {
        var kinds = Enum.GetValues<GiantPropKind>();
        var atlas = new TibiaPixelCanvas(FramesPerTile * GiantPropWidth, kinds.Length * GiantPropHeight);

        for (var row = 0; row < kinds.Length; row++)
        {
            var kind = kinds[row];
            _giantPropRows[kind] = row;
            for (var f = 0; f < FramesPerTile; f++)
            {
                var cell = new TibiaPixelCanvas(GiantPropWidth, GiantPropHeight);
                if (!TryPaintOtspGiantProp(cell, kind, f))
                {
                    PaintGiantProp64x96(cell, kind, f);
                    cell.RefinePixelArtInRect(1, 1, GiantPropWidth - 2, GiantPropHeight - 2, applyInternalAA: true);
                }
                atlas.BlitFrom(cell, f * GiantPropWidth, row * GiantPropHeight);
            }
        }

        return atlas;
    }

    private static void PaintGiantProp64x96(TibiaPixelCanvas c, GiantPropKind kind, int f)
    {
        var sway = f == 1 ? 1 : (f == 3 ? -1 : 0);
        switch (kind)
        {
            case GiantPropKind.GiantTreeOak:
                PaintGiantTree(c, new Color(132, 86, 46), new Color(96, 60, 30), new Color(56, 34, 18),
                    new Color(128, 206, 76), new Color(72, 148, 48), new Color(36, 86, 28), sway, f, hasBlossoms: false, hasHangingMoss: false);
                break;

            case GiantPropKind.GiantTreeCherry:
                PaintGiantTree(c, new Color(114, 76, 60), new Color(82, 52, 42), new Color(48, 30, 24),
                    new Color(255, 208, 232), new Color(242, 138, 188), new Color(176, 74, 128), sway, f, hasBlossoms: true, hasHangingMoss: false);
                break;

            case GiantPropKind.GiantTreeSwamp:
                PaintGiantTree(c, new Color(98, 88, 64), new Color(68, 62, 46), new Color(40, 36, 26),
                    new Color(118, 158, 76), new Color(74, 112, 54), new Color(38, 64, 34), sway, f, hasBlossoms: false, hasHangingMoss: true);
                break;

            case GiantPropKind.GiantTreePine:
            {
                // Pinheiro Alpino Gigante 2×2 coberto de neve!
                c.FillRectShaded(26, 66, 12, 24, new Color(124, 82, 48), new Color(88, 56, 32), new Color(54, 34, 18));
                c.DrawLine(26, 86, 16, 92, new Color(96, 62, 34), 3);
                c.DrawLine(38, 86, 48, 92, new Color(62, 38, 20), 3);
                for (var layer = 0; layer < 4; layer++)
                {
                    var topY = 6 + (layer * 16);
                    var h = 24;
                    for (var dy = 0; dy < h; dy++)
                    {
                        var hw = (int)(dy * (0.72f + layer * 0.14f)) + 2;
                        for (var x = 32 - hw + sway; x <= 32 + hw + sway; x++)
                        {
                            var snowLine = 7 + (TibiaPixelCanvas.PixelHash(x, layer, 91) % 4);
                            var col = dy < snowLine
                                ? (x < 32 ? new Color(244, 252, 255) : new Color(196, 222, 242))
                                : (x < 32 ? new Color(68, 138, 92) : new Color(34, 84, 58));
                            c.SetPixel(x, topY + dy, col);
                        }
                    }
                }
                c.AddOutlineInRect(2, 4, 60, 90, new Color(18, 34, 28));
                break;
            }

            case GiantPropKind.GiantTreeMushroom:
            {
                // Cogumelo Gigante Bioluminescente 2×2!
                c.FillCapsuleShaded(32, 86, 32, 44, 10f, new Color(242, 236, 224), new Color(206, 196, 180), new Color(148, 138, 124));
                c.FillEllipseShaded(32 + sway, 34, 28f, 19f, new Color(214, 108, 254), new Color(152, 58, 212), new Color(86, 28, 138));
                var glow = f is 1 or 2 ? new Color(182, 255, 246) : new Color(108, 232, 220);
                c.FillCircle(18 + sway, 28, 4.5f, glow);
                c.FillCircle(42 + sway, 26, 4.0f, glow);
                c.FillCircle(30 + sway, 38, 3.6f, glow);
                c.FillCircle(48 + sway, 36, 3.0f, glow);
                c.FillCircle(14 + sway, 38, 2.8f, glow);
                // Esporos flutuando
                c.FillCircle(12 + f * 3, 56 - f * 2, 1.8f, glow);
                c.FillCircle(52 - f * 2, 52 - f * 3, 1.8f, glow);
                c.AddOutlineInRect(2, 12, 60, 82, new Color(34, 14, 54));
                break;
            }

            case GiantPropKind.GiantMountain:
            case GiantPropKind.GiantVolcanicMountain:
            {
                var volcanic = kind == GiantPropKind.GiantVolcanicMountain;
                var snowLit = volcanic ? new Color(255, 132, 34) : new Color(246, 252, 255);
                var snowDark = volcanic ? new Color(196, 46, 16) : new Color(186, 210, 232);
                var rockLit = volcanic ? new Color(92, 80, 82) : new Color(148, 136, 122);
                var rockMid = volcanic ? new Color(62, 54, 58) : new Color(108, 98, 88);
                var rockDark = volcanic ? new Color(36, 30, 34) : new Color(68, 60, 54);

                // Montanha Gigante 2×2 com cume principal + picos secundários laterais e sulcos rochosos!
                for (var y = 6; y < 93; y++)
                {
                    var frac = (y - 6) / 87f;
                    var halfW = Math.Clamp((int)(frac * 31f) + 2, 2, 31);
                    for (var x = 32 - halfW; x <= 32 + halfW; x++)
                    {
                        var ridgeOff = (int)(MathF.Sin(y * 0.14f) * 3.5f);
                        var isLit = x < 32 + ridgeOff;
                        var snowHeight = 28 + (TibiaPixelCanvas.PixelHash(x, 3, 19) % 8);
                        var isPeakTop = y < snowHeight;

                        Color col;
                        if (isPeakTop)
                        {
                            col = isLit ? snowLit : snowDark;
                        }
                        else
                        {
                            var crack = TibiaPixelCanvas.PixelHash(x / 2, y / 3, 44) % 9 == 0;
                            col = crack ? rockDark : (isLit ? (x < 24 ? rockLit : rockMid) : rockDark);
                        }
                        c.SetPixel(x, y, col);
                    }
                }

                // Veias de lava brilhando na montanha vulcânica!
                if (volcanic)
                {
                    var glowCol = f % 2 == 0 ? new Color(255, 224, 92) : new Color(255, 148, 36);
                    c.DrawLine(32, 8, 24, 44, glowCol, 2);
                    c.DrawLine(32, 10, 42, 52, new Color(255, 104, 24), 2);
                    c.FillCircle(32, 8, 4f, new Color(255, 178, 52));
                    // Fumaça subindo do cume
                    c.FillCircle(30 + (f * 2), 4, 3f, new Color(96, 86, 92, 160));
                }

                c.AddOutlineInRect(0, 4, 64, 91, new Color(22, 18, 20));
                break;
            }
        }
    }

    private static void PaintGiantTree(
        TibiaPixelCanvas c,
        Color trunkLit,
        Color trunkMid,
        Color trunkDark,
        Color leafLit,
        Color leafMid,
        Color leafDark,
        int sway,
        int f,
        bool hasBlossoms,
        bool hasHangingMoss)
    {
        // Raízes maciças abraçando os 2 tiles inferiores
        c.FillCapsuleShaded(28, 76, 12, 89, 5f, trunkLit, trunkMid, trunkDark);
        c.FillCapsuleShaded(36, 76, 52, 89, 5f, trunkMid, trunkDark, new Color(34, 20, 12));
        c.FillCapsuleShaded(32, 78, 32, 91, 4.5f, trunkLit, trunkMid, trunkDark);

        // Tronco colossal nodoso com sulcos de casca
        c.FillRectShaded(23, 48, 18, 36, trunkLit, trunkMid, trunkDark, ditherSeed: 73);
        c.DrawLine(28, 52, 26, 82, trunkDark, 2);
        c.DrawLine(35, 50, 37, 80, trunkDark, 2);
        c.DrawLine(25, 56, 25, 78, TibiaPixelCanvas.AdjustBrightness(trunkLit, 18));

        // Copa colossal em 5 grandes clusters 3/4 estilo Tibia!
        c.FillCircleShaded(18 + sway, 42, 16f, leafLit, leafMid, leafDark);
        c.FillCircleShaded(46 + sway, 42, 16f, leafLit, leafMid, leafDark);
        c.FillCircleShaded(32 + sway, 48, 17f, leafLit, leafMid, leafDark);
        c.FillCircleShaded(22 + sway, 26, 17f, leafLit, leafMid, leafDark);
        c.FillCircleShaded(42 + sway, 26, 17f, leafLit, leafMid, leafDark);
        c.FillCircleShaded(32 + sway, 19, 18f, leafLit, leafMid, leafDark);

        // Textura orgânica de folhas iluminadas
        var specLeaf = TibiaPixelCanvas.AdjustBrightness(leafLit, 28);
        for (var i = 0; i < 28; i++)
        {
            var lx = 12 + (TibiaPixelCanvas.PixelHash(i, 1, 55) % 40) + sway;
            var ly = 8 + (TibiaPixelCanvas.PixelHash(i, 2, 55) % 36);
            if (c.GetPixel(lx, ly).A > 180)
                c.FillRect(lx, ly, 2, 2, i % 3 == 0 ? specLeaf : leafLit);
        }

        if (hasBlossoms)
        {
            // Pétalas caindo suavemente!
            c.FillRect(14 + f * 3, 64 + f * 4, 2, 2, new Color(255, 206, 232));
            c.FillRect(48 - f * 2, 68 + f * 3, 2, 2, new Color(255, 182, 218));
        }

        if (hasHangingMoss)
        {
            int[] vxList = [10, 18, 26, 38, 46, 54];
            for (var i = 0; i < vxList.Length; i++)
            {
                var vx = vxList[i] + sway;
                var len = 12 + ((i * 3 + f) % 8);
                c.DrawLine(vx, 52, vx + ((i & 1) == 0 ? -1 : 1), 52 + len, i % 2 == 0 ? leafLit : leafMid, 2);
            }
        }

        c.AddOutlineInRect(1, 1, 62, 93, new Color(20, 30, 16));
    }
}
