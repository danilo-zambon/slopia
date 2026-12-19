using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Core.Sprites;

namespace Slopia.Client.Graphics;

/// <summary>
/// Atlas arquitetônico estilo Tibia 45° oblíquo:
/// - Telhados inclinados clássicos de telha cerâmica (Terracotta), ardósia (SlateBlue) e madeira/palha (Thatch)
///   que cobrem as casas do lado de fora e somem suavemente quando o jogador entra!
/// - Acessórios de parede: janelas medievais com venezianas (dia + acesas à noite), tochas de parede animadas (4 quadros)
///   e musgo na base de muros.
/// - Camada de "Mapping" estilo Tibia: rachaduras em pedra, tufos de grama, tapetes internos e velas/canecas sobre mesas!
/// </summary>
public sealed partial class TibiaTerrainAtlas
{
    public Texture2D RoofsTexture { get; private set; } = null!;
    public Texture2D WallArchTexture { get; private set; } = null!;

    public enum RoofStyle : byte
    {
        Terracotta = 0, // Telhado vermelho-ocre clássico de Thais / Vila de Slopia / Bastilha
        SlateBlue = 1,  // Telhado de ardósia azul-cinza da Cidadela Astral / torres de pedra
        Thatch = 2      // Telhado rústico de madeira/palha para cabanas e tavernas
    }

    public enum RoofPiece : byte
    {
        Body = 0,
        NorthRidge = 1,
        SouthEave = 2,
        EastSide = 3
    }

    public enum WallArchKind : byte
    {
        WindowDay = 0,
        WindowNight = 1,
        WallTorch = 2,      // 4 quadros animados de chama + suporte de ferro!
        WallMossBase = 3,
        StoneCrack = 4,
        GrassTuft = 5,
        IndoorRugRed = 6,
        IndoorRugBlue = 7,
        TableCandle = 8     // 4 quadros animados de vela + caneca sobre mesas!
    }

    public Rectangle GetRoofSourceRect(RoofStyle style, RoofPiece piece) =>
        new((int)piece * HdTileSize, (int)style * HdTileSize, HdTileSize, HdTileSize);

    public Rectangle GetWallArchSourceRect(WallArchKind kind, int frame = 0)
    {
        var col = ((frame % FramesPerTile) + FramesPerTile) % FramesPerTile;
        return new Rectangle(col * HdTileSize, (int)kind * HdTileSize, HdTileSize, HdTileSize);
    }

    private static TibiaPixelCanvas BuildRoofsAtlas()
    {
        var styles = Enum.GetValues<RoofStyle>();
        var atlas = new TibiaPixelCanvas(4 * TileSize, styles.Length * TileSize);
        var pack = OtspSpritePack.Preferred;
        byte[]? tibiaShingleRgba = null;
        int shingleW = 0, shingleH = 0;
        if (pack is { IsFullTibiaClientPack: true } && pack.TryComposeItem(1158, out var sw, out var sh, out var sRgba))
        {
            tibiaShingleRgba = sRgba;
            shingleW = sw;
            shingleH = sh;
        }

        foreach (var style in styles)
        {
            var (hi, mid, dark, deep, trim) = style switch
            {
                RoofStyle.Terracotta => (
                    new Color(196, 98, 62),
                    new Color(156, 68, 42),
                    new Color(112, 44, 28),
                    new Color(64, 24, 18),
                    new Color(148, 108, 66)),
                RoofStyle.SlateBlue => (
                    new Color(126, 142, 168),
                    new Color(88, 102, 128),
                    new Color(58, 68, 90),
                    new Color(32, 38, 54),
                    new Color(164, 166, 174)),
                _ => ( // Thatch
                    new Color(188, 152, 86),
                    new Color(148, 114, 58),
                    new Color(104, 78, 38),
                    new Color(60, 44, 22),
                    new Color(116, 78, 42))
            };

            for (var p = 0; p < 4; p++)
            {
                var piece = (RoofPiece)p;
                var cell = new TibiaPixelCanvas(TileSize, TileSize);
                if (tibiaShingleRgba is not null)
                {
                    if (style == RoofStyle.Terracotta)
                        cell.BlitRgba(tibiaShingleRgba, shingleW, shingleH, 0, 0, TileSize, TileSize);
                    else
                        cell.BlitRgbaPaletteMapped(tibiaShingleRgba, shingleW, shingleH, 0, 0, TileSize, TileSize, deep, mid, hi);
                    PaintTibiaRoofEdgeTrim(cell, piece, hi, dark, deep, trim);
                }
                else
                {
                    PaintRoofPiece(cell, style, piece, hi, mid, dark, deep, trim);
                }
                atlas.BlitFrom(cell, p * TileSize, (int)style * TileSize);
            }
        }

        return atlas;
    }

    private static void PaintRoofPiece(
        TibiaPixelCanvas c,
        RoofStyle style,
        RoofPiece piece,
        Color hi,
        Color mid,
        Color dark,
        Color deep,
        Color trim)
    {
        var outline = new Color(18, 14, 16);

        // Textura base de telhas em fileiras sobrepostas estilo Tibia (4 fileiras por tile 32×32)
        for (var y = 0; y < 32; y++)
        {
            var rowIdx = y / 8;
            var localY = y % 8;
            var colOff = (rowIdx & 1) == 0 ? 0 : 4;

            for (var x = 0; x < 32; x++)
            {
                var tileCol = (x + colOff) % 8;
                var hash = TibiaPixelCanvas.PixelHash(x / 8 + rowIdx * 7, y / 8, (int)style * 97 + (int)piece * 13);
                var shade = localY switch
                {
                    0 => deep,
                    1 => hi,
                    2 or 3 => (hash % 3 == 0 ? hi : mid),
                    4 or 5 => mid,
                    6 => dark,
                    _ => deep
                };

                if (tileCol == 0)
                    shade = TibiaPixelCanvas.LerpColor(shade, deep, 0.55f);
                else if (tileCol == 1 && localY is >= 1 and <= 4)
                    shade = TibiaPixelCanvas.LerpColor(shade, hi, 0.35f);

                // Sutil variação de telha individual (dá textura artesanal clássica do Tibia!)
                var grain = (TibiaPixelCanvas.PixelHash(x, y, 409) % 13) - 6;
                c.SetPixel(x, y, TibiaPixelCanvas.AdjustBrightness(shade, grain));
            }
        }

        if (piece == RoofPiece.NorthRidge)
        {
            // Cumeeira iluminada a Noroeste (borda superior do telhado)
            c.FillRect(0, 0, 32, 2, outline);
            c.FillRect(0, 2, 32, 2, TibiaPixelCanvas.LerpColor(hi, Color.White, 0.25f));
            c.FillRect(0, 4, 32, 2, hi);
            c.DrawLine(0, 6, 31, 6, dark);
        }
        else if (piece == RoofPiece.SouthEave)
        {
            // Beiral inferior com pontas de telhas recortadas + vigas de madeira sombreadas por baixo
            c.FillRect(0, 25, 32, 5, deep);
            for (var x = 0; x < 32; x += 8)
            {
                // Ponta curva da telha pendendo sobre o beiral
                c.FillRect(x + 1, 24, 6, 3, dark);
                c.FillRect(x + 2, 26, 4, 1, deep);
                // Caibro de madeira por baixo do beiral
                c.FillRect(x + 3, 28, 2, 3, trim);
                c.SetPixel(x + 3, 30, outline);
                c.SetPixel(x + 4, 30, outline);
            }
            c.DrawLine(0, 27, 31, 27, outline);
            c.DrawLine(0, 31, 31, 31, new Color(14, 12, 16, 175));
        }
        else if (piece == RoofPiece.EastSide)
        {
            // Face lateral Leste sombreada em 45° (dá a profundidade oblíqua NW→SE do Tibia!)
            for (var y = 0; y < 32; y++)
            {
                for (var x = 22; x < 32; x++)
                {
                    var p = c.GetPixel(x, y);
                    c.SetPixel(x, y, TibiaPixelCanvas.LerpColor(p, deep, 0.48f));
                }
                c.SetPixel(22, y, trim);
                c.SetPixel(30, y, outline);
                c.SetPixel(31, y, outline);
            }
        }
    }

    private static void PaintTibiaRoofEdgeTrim(
        TibiaPixelCanvas c,
        RoofPiece piece,
        Color hi,
        Color dark,
        Color deep,
        Color trim)
    {
        var outline = new Color(18, 14, 16);
        if (piece == RoofPiece.NorthRidge)
        {
            c.FillRect(0, 0, 32, 1, outline);
            c.FillRect(0, 1, 32, 2, TibiaPixelCanvas.LerpColor(hi, Color.White, 0.22f));
            c.DrawLine(0, 3, 31, 3, dark);
        }
        else if (piece == RoofPiece.SouthEave)
        {
            c.DrawLine(0, 29, 31, 29, deep);
            c.DrawLine(0, 30, 31, 30, outline);
            for (var x = 3; x < 32; x += 8)
                c.FillRect(x, 30, 2, 2, trim);
        }
        else if (piece == RoofPiece.EastSide)
        {
            for (var y = 0; y < 32; y++)
            {
                for (var x = 26; x < 32; x++)
                    c.SetPixel(x, y, TibiaPixelCanvas.LerpColor(c.GetPixel(x, y), deep, 0.45f));
                c.SetPixel(31, y, outline);
            }
        }
    }

    private static TibiaPixelCanvas BuildWallArchAtlas()
    {
        var kinds = Enum.GetValues<WallArchKind>();
        var atlas = new TibiaPixelCanvas(FramesPerTile * TileSize, kinds.Length * TileSize);
        var pack = OtspSpritePack.Preferred;
        var fullTibia = pack is { IsFullTibiaClientPack: true };

        for (var f = 0; f < FramesPerTile; f++)
        {
            // 0. Janela medieval (Dia)
            var winDay = new TibiaPixelCanvas(TileSize, TileSize);
            PaintMedievalWindow(winDay, litNight: false, f);
            atlas.BlitFrom(winDay, f * TileSize, (int)WallArchKind.WindowDay * TileSize);

            // 1. Janela medieval acesa (Entardecer/Noite)
            var winNight = new TibiaPixelCanvas(TileSize, TileSize);
            PaintMedievalWindow(winNight, litNight: true, f);
            atlas.BlitFrom(winNight, f * TileSize, (int)WallArchKind.WindowNight * TileSize);

            // 2. Tocha de parede real do Tibia (#2010/#2011) ou fallback
            var torch = new TibiaPixelCanvas(TileSize, TileSize);
            if (!(fullTibia && pack!.TryGetItem(2010, out var torchThing) &&
                  pack.TryComposeItem(2010, out var tw, out var th, out var tRgba, phase: torchThing.Phases > 1 ? (f % torchThing.Phases) : 0)))
            {
                PaintWallTorch(torch, f);
            }
            else
            {
                torch.BlitRgba(tRgba, tw, th, 0, 0, Math.Min(32, tw), Math.Min(32, th), Math.Max(0, tw - 32), Math.Max(0, th - 32), Math.Min(32, tw), Math.Min(32, th));
            }
            atlas.BlitFrom(torch, f * TileSize, (int)WallArchKind.WallTorch * TileSize);

            // 3. Musgo real do Tibia (#4575..#4578)
            var moss = new TibiaPixelCanvas(TileSize, TileSize);
            if (!(fullTibia && pack!.TryComposeItem(4575 + (f & 3), out var mw, out var mh, out var mRgba)))
                PaintWallMossBase(moss, f);
            else
                moss.BlitRgba(mRgba, mw, mh, 0, 0, Math.Min(32, mw), Math.Min(32, mh));
            atlas.BlitFrom(moss, f * TileSize, (int)WallArchKind.WallMossBase * TileSize);

            // 4. Pedrinhas/rachaduras reais de piso do Tibia (#4569..#4572)
            var crack = new TibiaPixelCanvas(TileSize, TileSize);
            if (!(fullTibia && pack!.TryComposeItem(4569 + (f & 3), out var cw, out var ch, out var cRgba)))
                PaintStoneCrack(crack, f);
            else
                crack.BlitRgba(cRgba, cw, ch, 0, 0, Math.Min(32, cw), Math.Min(32, ch));
            atlas.BlitFrom(crack, f * TileSize, (int)WallArchKind.StoneCrack * TileSize);

            // 5. Tufos de grama/trevos reais do Tibia (#3735, #3739, #3740, #3741)
            int[] tuftIds = [3735, 3739, 3740, 3741];
            var tuft = new TibiaPixelCanvas(TileSize, TileSize);
            if (!(fullTibia && pack!.TryComposeItem(tuftIds[f & 3], out var gtw, out var gth, out var gtRgba)))
                PaintGrassTuftAndPebbles(tuft, f);
            else
                tuft.BlitRgba(gtRgba, gtw, gth, 0, 0, Math.Min(32, gtw), Math.Min(32, gth));
            atlas.BlitFrom(tuft, f * TileSize, (int)WallArchKind.GrassTuft * TileSize);

            // 6. Tapete interno vermelho real (para casas/tavernas/lojas)
            var rugRed = new TibiaPixelCanvas(TileSize, TileSize);
            PaintIndoorRug(rugRed, new Color(152, 38, 42), new Color(110, 24, 28), new Color(216, 178, 86));
            atlas.BlitFrom(rugRed, f * TileSize, (int)WallArchKind.IndoorRugRed * TileSize);

            // 7. Tapete interno azul-arcano (para bibliotecas/templos/Cidadela)
            var rugBlue = new TibiaPixelCanvas(TileSize, TileSize);
            PaintIndoorRug(rugBlue, new Color(46, 78, 146), new Color(28, 52, 102), new Color(204, 188, 128));
            atlas.BlitFrom(rugBlue, f * TileSize, (int)WallArchKind.IndoorRugBlue * TileSize);

            // 8. Vela acesa + caneca sobre mesas de madeira (4 quadros de chama cintilante!)
            var candle = new TibiaPixelCanvas(TileSize, TileSize);
            PaintTableCandleAndMug(candle, f);
            atlas.BlitFrom(candle, f * TileSize, (int)WallArchKind.TableCandle * TileSize);
        }

        return atlas;
    }

    private static void PaintMedievalWindow(TibiaPixelCanvas c, bool litNight, int f)
    {
        var outline = new Color(18, 14, 18);
        var woodLit = new Color(148, 98, 56);
        var woodMid = new Color(108, 68, 36);
        var woodDark = new Color(64, 38, 22);
        var sillHi = new Color(186, 182, 172);
        var sillDark = new Color(92, 88, 84);

        // Moldura externa + venezianas abertas nas laterais (x = 5..26, y = 7..23)
        c.FillRect(5, 7, 4, 15, woodMid);
        c.DrawLine(6, 8, 6, 20, woodLit);
        c.FillRect(23, 7, 4, 15, woodMid);
        c.DrawLine(24, 8, 24, 20, woodLit);

        // Caixa da janela
        c.FillRect(9, 7, 14, 15, woodDark);
        if (litNight)
        {
            var flicker = (f & 1) == 0 ? 0 : 12;
            var warmHi = new Color(255, 226 - flicker, 124);
            var warmMid = new Color(238, 166 - flicker, 62);
            var warmEdge = new Color(172, 92, 34);
            c.FillRect(10, 8, 12, 13, warmEdge);
            c.FillRect(11, 9, 10, 11, warmMid);
            c.FillRect(12, 11, 8, 7, warmHi);
        }
        else
        {
            var glassDeep = new Color(26, 36, 52);
            var glassMid = new Color(42, 60, 82);
            var glassGlint = new Color(118, 148, 176);
            c.FillRect(10, 8, 12, 13, glassDeep);
            c.FillRect(11, 9, 10, 10, glassMid);
            c.DrawLine(12, 10, 14, 12, glassGlint);
            c.DrawLine(17, 10, 19, 12, glassGlint);
        }

        // Grade cruzada de chumbo da janela medieval
        c.FillRect(15, 8, 2, 13, woodDark);
        c.FillRect(10, 14, 12, 2, woodDark);

        // Parapeito de pedra 3D abaixo da janela
        c.FillRect(7, 22, 18, 3, sillDark);
        c.DrawLine(7, 22, 24, 22, sillHi);
        c.AddOutlineInRect(4, 6, 24, 20, outline);
    }

    private static void PaintWallTorch(TibiaPixelCanvas c, int f)
    {
        var outline = new Color(16, 14, 18);
        var ironHi = new Color(138, 144, 156);
        var ironDark = new Color(54, 56, 66);
        var wood = new Color(114, 72, 38);

        // Brilho quente suave ao redor da chama
        var glowA = f switch { 1 => 92, 2 => 116, 3 => 86, _ => 72 };
        c.FillCircle(16, 11, 8.5f, new Color(255, 168, 48, glowA));

        // Suporte de ferro preso à parede + cabo da tocha
        c.FillRect(13, 18, 6, 3, ironDark);
        c.DrawLine(13, 18, 18, 18, ironHi);
        c.FillRect(15, 14, 2, 10, wood);
        c.FillRect(14, 13, 4, 3, ironDark);
        c.DrawLine(14, 13, 17, 13, ironHi);

        // Chama animada em 4 quadros (dançando levemente NW/NE)
        var sway = f switch { 1 => -1, 3 => 1, _ => 0 };
        var flameH = f is 1 or 2 ? 7 : 6;
        c.FillEllipse(16 + sway, 10, 3.0f, flameH * 0.52f, new Color(238, 92, 22));
        c.FillEllipse(16 + sway, 10, 2.0f, flameH * 0.42f, new Color(255, 182, 42));
        c.FillRect(15 + sway, 9, 2, 3, new Color(255, 248, 186));
        c.SetPixel(16 + sway, 6 - (f & 1), new Color(255, 212, 92));
        c.AddOutlineInRect(11, 5, 10, 20, outline);
    }

    private static void PaintWallMossBase(TibiaPixelCanvas c, int variant)
    {
        var mossDark = new Color(46, 74, 36, 195);
        var mossMid = new Color(68, 104, 48, 205);
        var mossHi = new Color(98, 138, 66, 185);
        var seed = 881 + variant * 131;

        for (var i = 0; i < 12; i++)
        {
            var x = 2 + (TibiaPixelCanvas.PixelHash(i, 1, seed) % 27);
            var h = 2 + (TibiaPixelCanvas.PixelHash(i, 2, seed) % 5);
            for (var dy = 0; dy < h; dy++)
            {
                var y = 30 - dy;
                var col = dy == 0 ? mossDark : (dy == h - 1 ? mossHi : mossMid);
                c.BlendPixel(x, y, col);
                if ((i & 1) == 0 && x + 1 < 31)
                    c.BlendPixel(x + 1, y, mossDark);
            }
        }
    }

    private static void PaintStoneCrack(TibiaPixelCanvas c, int variant)
    {
        var dark = new Color(26, 26, 32, 165);
        var edge = new Color(176, 174, 168, 72);
        var seed = 521 + variant * 79;
        var cx = 8 + (TibiaPixelCanvas.PixelHash(1, 2, seed) % 14);
        var cy = 8 + (TibiaPixelCanvas.PixelHash(3, 4, seed) % 14);

        // Ramificação orgânica de trinca em laje de pedra
        for (var step = 0; step < 9; step++)
        {
            c.BlendPixel(cx, cy, dark);
            c.BlendPixel(cx, cy + 1, edge);
            if (step == 4)
            {
                c.BlendPixel(cx + 1, cy - 1, dark);
                c.BlendPixel(cx + 2, cy - 2, dark);
            }
            cx = Math.Clamp(cx + ((TibiaPixelCanvas.PixelHash(step, 5, seed) % 3) - 1), 3, 28);
            cy = Math.Clamp(cy + ((TibiaPixelCanvas.PixelHash(step, 7, seed) % 2)), 3, 28);
        }
    }

    private static void PaintGrassTuftAndPebbles(TibiaPixelCanvas c, int variant)
    {
        var seed = 733 + variant * 89;
        var grassDark = new Color(46, 82, 34, 215);
        var grassHi = new Color(96, 138, 62, 215);
        var pebbleDark = new Color(78, 76, 72, 200);
        var pebbleHi = new Color(138, 134, 126, 200);

        for (var i = 0; i < 4; i++)
        {
            var x = 4 + (TibiaPixelCanvas.PixelHash(i, 1, seed) % 24);
            var y = 6 + (TibiaPixelCanvas.PixelHash(i, 2, seed) % 22);
            if (i < 3)
            {
                // Tufinho de grama 3-folhas estilo Tibia
                c.BlendPixel(x, y, grassDark);
                c.BlendPixel(x - 1, y - 1, grassHi);
                c.BlendPixel(x + 1, y - 1, grassHi);
                c.BlendPixel(x, y - 2, grassHi);
            }
            else
            {
                // Pedrinha pequena com luz NW
                c.BlendPixel(x, y, pebbleHi);
                c.BlendPixel(x + 1, y, pebbleDark);
                c.BlendPixel(x, y + 1, pebbleDark);
            }
        }
    }

    private static void PaintIndoorRug(TibiaPixelCanvas c, Color main, Color dark, Color gold)
    {
        // Tapete medieval elegante ocupando o interior do tile com franjas laterais
        c.FillRect(3, 3, 26, 26, dark);
        c.FillRect(4, 4, 24, 24, main);
        c.DrawLine(6, 6, 25, 6, gold);
        c.DrawLine(6, 25, 25, 25, gold);
        c.DrawLine(6, 6, 6, 25, gold);
        c.DrawLine(25, 6, 25, 25, gold);
        // Losango decorativo central
        for (var d = 0; d <= 5; d++)
        {
            c.SetPixel(16 - d, 11 + d, gold);
            c.SetPixel(16 + d, 11 + d, gold);
            c.SetPixel(16 - d, 21 - d, gold);
            c.SetPixel(16 + d, 21 - d, gold);
        }
        // Franjas douradas nas extremidades Leste/Oeste
        for (var y = 5; y <= 26; y += 3)
        {
            c.SetPixel(2, y, gold);
            c.SetPixel(29, y, gold);
        }
    }

    private static void PaintTableCandleAndMug(TibiaPixelCanvas c, int f)
    {
        var outline = new Color(20, 16, 18);
        // Halo suave da vela sobre a mesa
        var glowA = f is 1 or 2 ? 78 : 56;
        c.FillCircle(12, 11, 6.0f, new Color(255, 206, 86, glowA));

        // Vela branca + castiçal dourado no lado esquerdo da mesa
        c.FillRect(10, 15, 5, 2, new Color(196, 154, 52));
        c.FillRect(11, 11, 3, 4, new Color(242, 236, 218));
        var sway = f == 1 ? -1 : (f == 3 ? 1 : 0);
        c.SetPixel(12 + sway, 9, new Color(255, 246, 168));
        c.SetPixel(12 + sway, 10, new Color(255, 168, 42));

        // Caneca de taverna de madeira/espuma no lado direito da mesa
        c.FillRect(19, 13, 4, 5, new Color(138, 86, 44));
        c.DrawLine(19, 13, 22, 13, new Color(246, 240, 224)); // Espuma!
        c.SetPixel(23, 14, new Color(108, 66, 34));
        c.SetPixel(23, 16, new Color(108, 66, 34));
        c.AddOutlineInRect(9, 8, 16, 11, outline);
    }
}
