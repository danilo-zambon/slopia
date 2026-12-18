using Microsoft.Xna.Framework;

namespace Slopia.Client.Graphics;

/// <summary>
/// Sprites Pixel-Art Autênticos em Grade 32×32 Estilo Tibia (elevados via UpscaleToHd25D para 64×64 / 96×96!)
/// para todas as espécies que não possuem outfit correspondente em otsp.dat (Lobo, Lobo Glacial, Kitsune,
/// 6 Slimes, 3 Aranhas, Serpente/Cobra, Morcego, Fênix, Hidra 3-Cabeças, Ent, Golem, Cogumelo, Planta Carnívora
/// e Salamandra de Magma).
/// - Mesma densidade de pixel, contorno 1px escuro (#141018), paleta terrosa/vibrante e perspectiva 3/4 do OTSP!
/// - Anatomia REAL nas 4 direções (Sul, Norte, Leste, Oeste) e 4 quadros de caminhada — ZERO cabeças duplicadas!
/// </summary>
public sealed partial class TibiaCreatureAtlas
{
    private static readonly Color PxOutline = new(20, 16, 24);

    /// <summary>
    /// Desenha o monstro em grade pixel-art nativa 32×32 estilo Tibia na direção e quadro exatos,
    /// aplica contorno 1px estilo OTSP, eleva via UpscaleToHd25D (64×64 HD 2.5D) e encaixa no destino!
    /// </summary>
    internal static bool TryPaintTibiaPixelMonster(
        TibiaPixelCanvas dst,
        MonsterSpriteKind kind,
        FacingDirection dir,
        int frame)
    {
        var raw = new TibiaPixelCanvas(32, 32);
        var f = ((frame % 4) + 4) % 4;
        var drawDir = dir == FacingDirection.West ? FacingDirection.East : dir;

        var painted = kind switch
        {
            MonsterSpriteKind.Wolf => PaintPixelCanine(raw, drawDir, f,
                hi: new Color(188, 184, 178), mid: new Color(132, 126, 122), dk: new Color(76, 72, 74),
                belly: new Color(216, 210, 198), eye: new Color(255, 216, 62), isKitsune: false),
            MonsterSpriteKind.WolfFrost => PaintPixelCanine(raw, drawDir, f,
                hi: new Color(226, 244, 255), mid: new Color(142, 194, 232), dk: new Color(72, 114, 162),
                belly: new Color(246, 252, 255), eye: new Color(86, 246, 255), isKitsune: false),
            MonsterSpriteKind.Kitsune => PaintPixelCanine(raw, drawDir, f,
                hi: new Color(255, 192, 112), mid: new Color(232, 118, 56), dk: new Color(148, 56, 28),
                belly: new Color(255, 244, 224), eye: new Color(255, 236, 82), isKitsune: true),

            MonsterSpriteKind.SlimeGreen => PaintPixelSlime(raw, f, new Color(152, 246, 118), new Color(62, 188, 68), new Color(28, 106, 42), new Color(224, 255, 172)),
            MonsterSpriteKind.SlimeSnow => PaintPixelSlime(raw, f, new Color(224, 248, 255), new Color(126, 204, 242), new Color(56, 116, 174), Color.White),
            MonsterSpriteKind.SlimeMagma => PaintPixelSlime(raw, f, new Color(255, 214, 82), new Color(238, 92, 28), new Color(134, 28, 16), new Color(255, 246, 172)),
            MonsterSpriteKind.SlimeMushroom => PaintPixelSlime(raw, f, new Color(226, 148, 252), new Color(148, 64, 204), new Color(76, 28, 124), new Color(152, 255, 198)),
            MonsterSpriteKind.SlimeCrystal => PaintPixelSlime(raw, f, new Color(196, 254, 255), new Color(64, 206, 242), new Color(28, 102, 162), Color.White),
            MonsterSpriteKind.SlimeSakura => PaintPixelSlime(raw, f, new Color(255, 212, 236), new Color(236, 118, 182), new Color(148, 48, 108), new Color(255, 244, 250)),

            MonsterSpriteKind.Spider => PaintPixelSpider(raw, drawDir, f, new Color(92, 84, 98), new Color(54, 48, 60), new Color(28, 24, 34), new Color(255, 58, 58)),
            MonsterSpriteKind.SpiderLava => PaintPixelSpider(raw, drawDir, f, new Color(196, 72, 34), new Color(118, 34, 22), new Color(56, 18, 16), new Color(255, 216, 64)),
            MonsterSpriteKind.SpiderIce => PaintPixelSpider(raw, drawDir, f, new Color(168, 232, 255), new Color(84, 158, 212), new Color(42, 82, 134), new Color(236, 252, 255)),

            MonsterSpriteKind.Serpent => PaintPixelSerpent(raw, drawDir, f),
            MonsterSpriteKind.Bat => PaintPixelBat(raw, drawDir, f),
            MonsterSpriteKind.Phoenix => PaintPixelPhoenix(raw, drawDir, f),
            MonsterSpriteKind.Hydra => PaintPixelHydra(raw, drawDir, f),
            MonsterSpriteKind.Ent => PaintPixelEnt(raw, drawDir, f),
            MonsterSpriteKind.Golem => PaintPixelGolem(raw, drawDir, f),
            MonsterSpriteKind.Mushroom => PaintPixelMushroom(raw, drawDir, f),
            MonsterSpriteKind.Plant => PaintPixelPlant(raw, drawDir, f),
            MonsterSpriteKind.FireBeast => PaintPixelFireBeast(raw, drawDir, f),
            _ => false
        };

        if (!painted)
            return false;

        // Contorno 1px escuro autêntico de Tibia em 32×32!
        raw.AddOutlineInRect(1, 1, 30, 30, PxOutline);

        // Espelha horizontalmente para Oeste mantendo a silhueta lateral limpa
        if (dir == FacingDirection.West)
        {
            var flip = new TibiaPixelCanvas(32, 32);
            for (var y = 0; y < 32; y++)
                for (var x = 0; x < 32; x++)
                    flip.SetPixel(31 - x, y, raw.GetPixel(x, y));
            raw = flip;
        }

        // Mesmo pipeline UpscaleToHd25D (Scale2x + relevo 2.5D NW→SE) usado nos sprites OTSP!
        var hd = raw.UpscaleToHd25D(32, 32, reliefStrength: 0.24f);
        if (dst.Width == 64 && dst.Height == 64)
        {
            dst.BlitFrom(hd, 0, 0);
            return true;
        }

        var hdRgba = new byte[hd.Width * hd.Height * 4];
        for (var i = 0; i < hd.Pixels.Length; i++)
        {
            var p = hd.Pixels[i];
            var o = i * 4;
            hdRgba[o] = p.R;
            hdRgba[o + 1] = p.G;
            hdRgba[o + 2] = p.B;
            hdRgba[o + 3] = p.A;
        }
        dst.BlitRgba(hdRgba, hd.Width, hd.Height, 0, 0, dst.Width, dst.Height);
        return true;
    }

    // -------------------------------------------------------------------------
    // 1. LOBO / LOBO GLACIAL / KITSUNE (Canídeo 3/4 estilo Tibia!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelCanine(
        TibiaPixelCanvas c, FacingDirection dir, int f,
        Color hi, Color mid, Color dk, Color belly, Color eye, bool isKitsune)
    {
        var bob = (f == 1 || f == 3) ? -1 : 0;
        var stA = f == 1 ? -2 : (f == 3 ? 2 : 0);
        var stB = -stA;
        var nose = new Color(28, 24, 30);

        if (dir == FacingDirection.East)
        {
            // Cauda peluda atrás (Kitsune com 3 caudas erguidas!)
            if (isKitsune)
            {
                DrawThickPx(c, 9, 17 + bob, 4, 10 + bob, hi, mid);
                DrawThickPx(c, 9, 18 + bob, 3, 15 + bob, mid, dk);
                DrawThickPx(c, 10, 19 + bob, 5, 20 + bob, hi, mid);
                c.SetPixel(4, 10 + bob, belly); c.SetPixel(3, 15 + bob, belly);
            }
            else
            {
                DrawThickPx(c, 9, 17 + bob, 4, 13 + (f & 1), hi, dk);
                c.SetPixel(4, 13 + (f & 1), belly);
            }

            // Patas traseiras (mais escuras)
            DrawLeg(c, 11 + stB, 21, 11 + stB, 28, dk, dk);
            DrawLeg(c, 19 + stA, 21, 20 + stA, 28, dk, dk);

            // Tronco esguio de lobo + peito claro
            c.FillEllipse(15.5f, 18.5f + bob, 6.8f, 4.2f, mid);
            c.FillEllipse(15.0f, 16.5f + bob, 5.5f, 2.0f, hi);
            c.FillEllipse(17.5f, 20.5f + bob, 4.2f, 1.8f, belly);
            c.FillEllipse(14.5f, 20.8f + bob, 4.0f, 1.3f, dk);

            // Patas dianteiras iluminadas
            DrawLeg(c, 10 + stA, 20, 9 + stA, 29, mid, hi);
            DrawLeg(c, 20 + stB, 20, 21 + stB, 29, mid, hi);

            // Pescoço + Juba + Cabeça lupina alongada para a direita!
            c.FillCircle(21, 15 + bob, 3.8f, hi);
            c.FillRect(22, 13 + bob, 5, 4, mid);
            c.FillRect(24, 14 + bob, 5, 3, hi);     // Focinho comprido
            c.FillRect(25, 16 + bob, 4, 1, belly);  // Mandíbula clara
            c.SetPixel(28, 14 + bob, nose);         // Trufa preta na ponta
            c.SetPixel(26, 17 + bob, Color.White);  // Presa
            // Orelhas pontudas eretas
            c.FillRect(19, 9 + bob, 2, 4, dk); c.SetPixel(20, 10 + bob, hi);
            c.FillRect(22, 9 + bob, 2, 4, mid); c.SetPixel(22, 10 + bob, belly);
            // Olho feroz
            c.SetPixel(24, 13 + bob, eye);
            c.SetPixel(25, 13 + bob, nose);
        }
        else if (dir == FacingDirection.North)
        {
            // Costas do lobo (olhando para cima — sem rosto!)
            DrawLeg(c, 11, 20 + stA / 2, 10, 28 + stA / 2, dk, mid);
            DrawLeg(c, 20, 20 + stB / 2, 21, 28 + stB / 2, dk, mid);
            c.FillEllipse(16, 17 + bob, 5.2f, 6.2f, mid);
            c.FillEllipse(16, 14 + bob, 4.2f, 3.0f, hi);
            // Cabeça vista por trás + orelhas pontudas
            c.FillCircle(16, 10 + bob, 3.8f, mid);
            c.FillRect(12, 6 + bob, 2, 4, dk); c.SetPixel(13, 7 + bob, hi);
            c.FillRect(18, 6 + bob, 2, 4, dk); c.SetPixel(18, 7 + bob, hi);
            // Cauda peluda em destaque atrás
            if (isKitsune)
            {
                DrawThickPx(c, 16, 22 + bob, 11, 28, hi, mid);
                DrawThickPx(c, 16, 22 + bob, 16, 29, belly, hi);
                DrawThickPx(c, 16, 22 + bob, 21, 28, hi, mid);
            }
            else
            {
                DrawThickPx(c, 16, 22 + bob, 16 + (f == 1 ? -2 : f == 3 ? 2 : 0), 29, hi, dk);
                c.SetPixel(16 + (f == 1 ? -2 : f == 3 ? 2 : 0), 29, belly);
            }
        }
        else // South (visão frontal 3/4 clássica de lobo Tibia!)
        {
            // Cauda atrás levantada à esquerda
            if (isKitsune)
            {
                DrawThickPx(c, 11, 16 + bob, 5, 9 + bob, hi, mid);
                DrawThickPx(c, 21, 16 + bob, 26, 9 + bob, hi, mid);
                c.SetPixel(5, 9 + bob, belly); c.SetPixel(26, 9 + bob, belly);
            }
            else
            {
                DrawThickPx(c, 11, 16 + bob, 6, 11 + (f & 1), hi, dk);
            }

            // Patas traseiras + corpo + patas dianteiras
            DrawLeg(c, 10, 20 + stB / 2, 9, 28, dk, mid);
            DrawLeg(c, 21, 20 + stA / 2, 22, 28, dk, mid);
            c.FillEllipse(16, 19 + bob, 5.8f, 5.2f, mid);
            c.FillEllipse(16, 17 + bob, 4.6f, 2.8f, hi);
            c.FillEllipse(16, 21 + bob, 3.4f, 2.6f, belly);
            DrawLeg(c, 12, 22 + stA / 2, 11, 29, hi, mid);
            DrawLeg(c, 19, 22 + stB / 2, 20, 29, hi, mid);

            // Cabeça lupina frontal com orelhas triangulares, focinho pronunciado e presas!
            c.FillCircle(16, 13 + bob, 4.4f, mid);
            c.FillEllipse(16, 11 + bob, 3.4f, 1.8f, hi);
            // Orelhas pontudas
            c.FillRect(11, 6 + bob, 3, 5, dk); c.SetPixel(12, 8 + bob, belly);
            c.FillRect(18, 6 + bob, 3, 5, dk); c.SetPixel(19, 8 + bob, belly);
            // Focinho frontal alongado
            c.FillRect(14, 14 + bob, 4, 4, belly);
            c.FillRect(15, 16 + bob, 2, 2, nose);
            c.SetPixel(14, 18 + bob, Color.White);
            c.SetPixel(17, 18 + bob, Color.White);
            // Olhos amarelos/azuis ferozes
            c.SetPixel(13, 12 + bob, eye); c.SetPixel(14, 12 + bob, eye);
            c.SetPixel(17, 12 + bob, eye); c.SetPixel(18, 12 + bob, eye);
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 2. SLIMES (Estilo Tibia: massa gelatinosa translúcida com brilho e bolhas)
    // -------------------------------------------------------------------------
    private static bool PaintPixelSlime(TibiaPixelCanvas c, int f, Color hi, Color mid, Color dk, Color spec)
    {
        var (rx, ry, cy) = f switch
        {
            1 => (10.5f, 6.2f, 22.0f),
            2 => (8.4f, 8.2f, 19.5f),
            3 => (9.0f, 7.6f, 20.5f),
            _ => (9.6f, 7.0f, 21.2f)
        };

        // Poça de base irregular (dá cara orgânica de Slime Tibia!)
        c.FillEllipse(16, 26.5f, rx + 1.2f, 2.4f, dk);
        c.FillEllipse(16, cy, rx, ry, mid);
        c.FillEllipse(15, cy - ry * 0.28f, rx * 0.68f, ry * 0.48f, hi);
        c.FillEllipse(16.5f, cy + ry * 0.35f, rx * 0.78f, ry * 0.30f, dk);

        // Brilho vítreo NW + bolhinhas internas
        c.FillRect(11, (int)(cy - ry * 0.55f), 3, 2, spec);
        c.SetPixel(10, (int)(cy - ry * 0.35f), spec);
        c.SetPixel(20, (int)(cy + 1), hi);
        c.SetPixel(13, (int)(cy + 3), hi);

        // Olhos escuros com pontinho de luz
        var ey = (int)(cy - 0.5f);
        c.FillRect(12, ey, 2, 2, PxOutline); c.SetPixel(12, ey, spec);
        c.FillRect(18, ey, 2, 2, PxOutline); c.SetPixel(18, ey, spec);
        return true;
    }

    // -------------------------------------------------------------------------
    // 3. ARANHAS (8 patas articuladas estilo Tibia Giant Spider!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelSpider(TibiaPixelCanvas c, FacingDirection dir, int f, Color hi, Color mid, Color dk, Color eye)
    {
        var bob = (f == 1 || f == 3) ? -1 : 0;
        var st = f == 1 ? 2 : (f == 3 ? -2 : 0);

        // 8 patas articuladas alternando passada em 4 quadros!
        for (var i = 0; i < 4; i++)
        {
            var swing = ((i & 1) == 0 ? st : -st);
            var ly = 12 + i * 4;
            c.DrawLine(12, ly + bob, 5, ly - 2 + swing, mid);
            c.DrawLine(5, ly - 2 + swing, 2, ly + 3 + swing, dk);
            c.DrawLine(20, ly + bob, 27, ly - 2 - swing, mid);
            c.DrawLine(27, ly - 2 - swing, 30, ly + 3 - swing, dk);
        }

        if (dir == FacingDirection.North)
        {
            c.FillCircle(16, 12 + bob, 4.0f, mid);
            c.FillEllipse(16, 20 + bob, 6.2f, 5.5f, mid);
            c.FillEllipse(15, 18 + bob, 4.0f, 3.0f, hi);
            c.FillRect(15, 19 + bob, 2, 3, eye); // Marca nas costas
        }
        else if (dir == FacingDirection.East)
        {
            c.FillEllipse(12, 17 + bob, 6.2f, 5.0f, mid);
            c.FillEllipse(11, 15 + bob, 4.0f, 2.5f, hi);
            c.FillCircle(20, 18 + bob, 4.0f, dk);
            c.FillCircle(20, 17 + bob, 3.0f, mid);
            c.SetPixel(23, 17 + bob, eye); c.SetPixel(22, 16 + bob, eye); c.SetPixel(23, 19 + bob, Color.White);
        }
        else // South
        {
            c.FillEllipse(16, 13 + bob, 6.2f, 5.2f, mid);
            c.FillEllipse(15, 11 + bob, 4.0f, 2.6f, hi);
            c.FillCircle(16, 20 + bob, 4.2f, dk);
            c.FillCircle(16, 19 + bob, 3.2f, mid);
            // Aglomerado de olhos aracnídeos + quelíceras
            c.SetPixel(13, 20 + bob, eye); c.SetPixel(15, 20 + bob, eye);
            c.SetPixel(17, 20 + bob, eye); c.SetPixel(19, 20 + bob, eye);
            c.SetPixel(14, 23 + bob, Color.White); c.SetPixel(17, 23 + bob, Color.White);
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 4. SERPENTE / COBRA (Cobra enrolada com capelo estilo Tibia!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelSerpent(TibiaPixelCanvas c, FacingDirection dir, int f)
    {
        var hi = new Color(118, 224, 96);
        var mid = new Color(56, 156, 62);
        var dk = new Color(26, 86, 38);
        var belly = new Color(224, 214, 128);
        var sw = f == 1 ? -2 : (f == 3 ? 2 : 0);

        // Corpo enrolado em S ondulando no chão
        c.FillEllipse(16 + sw / 2, 25, 9.5f, 3.4f, dk);
        c.FillEllipse(16 + sw / 2, 24, 8.8f, 2.8f, mid);
        c.FillEllipse(15 - sw / 2, 21, 7.2f, 2.6f, hi);
        c.FillEllipse(16 - sw / 2, 22, 5.2f, 1.4f, belly);

        // Pescoço erguido + capelo de naja
        DrawThickPx(c, 16 - sw / 2, 20, 16 + sw / 2, 11, mid, hi);
        if (dir == FacingDirection.North)
        {
            c.FillEllipse(16 + sw / 2, 11, 5.0f, 3.8f, mid);
            c.FillEllipse(16 + sw / 2, 10, 3.2f, 2.2f, dk);
            c.SetPixel(15 + sw / 2, 11, belly); c.SetPixel(17 + sw / 2, 11, belly);
        }
        else if (dir == FacingDirection.East)
        {
            c.FillEllipse(18 + sw / 2, 11, 4.5f, 3.2f, hi);
            c.FillRect(20 + sw / 2, 10, 5, 3, mid);
            c.SetPixel(22 + sw / 2, 10, new Color(255, 228, 56)); // Olho
            if ((f & 1) == 1) { c.SetPixel(25 + sw / 2, 12, new Color(236, 48, 62)); c.SetPixel(26 + sw / 2, 11, new Color(236, 48, 62)); }
        }
        else // South
        {
            c.FillEllipse(16 + sw / 2, 11, 5.4f, 3.6f, hi);
            c.FillEllipse(16 + sw / 2, 12, 3.0f, 2.4f, belly);
            c.FillCircle(16 + sw / 2, 9, 3.0f, mid);
            c.SetPixel(14 + sw / 2, 9, new Color(255, 228, 56));
            c.SetPixel(18 + sw / 2, 9, new Color(255, 228, 56));
            if ((f & 1) == 1) { c.DrawLine(16 + sw / 2, 12, 16 + sw / 2, 15, new Color(236, 48, 62)); }
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 5. MORCEGO (Asas membranosas batendo em 4 quadros!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelBat(TibiaPixelCanvas c, FacingDirection dir, int f)
    {
        var hi = new Color(118, 92, 134);
        var mid = new Color(68, 50, 84);
        var dk = new Color(34, 24, 44);
        var wingY = f switch { 1 => -4, 3 => 3, _ => 0 };
        var bob = f == 1 ? -1 : (f == 3 ? 1 : 0);

        // Asas de morcego recortadas
        c.FillTriangle(14, 15 + bob, 3, 10 + wingY, 6, 21 + bob, mid);
        c.FillTriangle(18, 15 + bob, 29, 10 + wingY, 26, 21 + bob, mid);
        c.DrawLine(14, 14 + bob, 3, 10 + wingY, hi);
        c.DrawLine(18, 14 + bob, 29, 10 + wingY, hi);
        c.DrawLine(12, 16 + bob, 7, 20 + bob, dk);
        c.DrawLine(20, 16 + bob, 25, 20 + bob, dk);

        // Corpo peludo + orelhas pontudas
        c.FillEllipse(16, 17 + bob, 3.8f, 4.8f, mid);
        c.FillCircle(16, 13 + bob, 3.2f, hi);
        c.FillRect(13, 8 + bob, 2, 4, dk);
        c.FillRect(17, 8 + bob, 2, 4, dk);
        if (dir != FacingDirection.North)
        {
            var ex = dir == FacingDirection.East ? 1 : 0;
            c.SetPixel(14 + ex, 13 + bob, new Color(255, 64, 72));
            c.SetPixel(17 + ex, 13 + bob, new Color(255, 64, 72));
            c.SetPixel(15 + ex, 15 + bob, Color.White);
            c.SetPixel(16 + ex, 15 + bob, Color.White);
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 6. FÊNIX (Ave flamejante com asas abertas e cauda dourada!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelPhoenix(TibiaPixelCanvas c, FacingDirection dir, int f)
    {
        var gold = new Color(255, 224, 82);
        var flame = new Color(246, 122, 34);
        var crim = new Color(188, 36, 28);
        var wingY = f switch { 1 => -4, 3 => 3, _ => 0 };
        var bob = f == 1 ? -1 : 0;

        // Plumas da cauda flamejante
        DrawThickPx(c, 16, 21 + bob, 11, 29, gold, flame);
        DrawThickPx(c, 16, 21 + bob, 16, 30, flame, crim);
        DrawThickPx(c, 16, 21 + bob, 21, 29, gold, flame);

        // Asas em chamas
        c.FillTriangle(14, 15 + bob, 2, 9 + wingY, 6, 21 + bob, crim);
        c.FillTriangle(18, 15 + bob, 30, 9 + wingY, 26, 21 + bob, crim);
        c.DrawLine(14, 14 + bob, 3, 9 + wingY, gold);
        c.DrawLine(18, 14 + bob, 29, 9 + wingY, gold);
        c.DrawLine(13, 16 + bob, 6, 17 + bob, flame);
        c.DrawLine(19, 16 + bob, 26, 17 + bob, flame);

        // Corpo + Cabeça + Crista dourada
        c.FillEllipse(16, 17 + bob, 4.2f, 5.4f, flame);
        c.FillEllipse(16, 16 + bob, 2.5f, 3.4f, gold);
        c.FillCircle(16, 10 + bob, 3.0f, crim);
        c.DrawLine(16, 7 + bob, 14, 4 + bob, gold);
        c.DrawLine(16, 7 + bob, 18, 4 + bob, gold);
        if (dir != FacingDirection.North)
        {
            var ex = dir == FacingDirection.East ? 1 : 0;
            c.SetPixel(15 + ex, 10 + bob, Color.White);
            c.SetPixel(17 + ex, 10 + bob, Color.White);
            c.FillRect(15 + ex, 11 + bob, 3, 2, gold); // Bico dourado
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 7. HIDRA (3 Cabeças serpentinas estilo Tibia!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelHydra(TibiaPixelCanvas c, FacingDirection dir, int f)
    {
        var hi = new Color(102, 224, 156);
        var mid = new Color(42, 152, 98);
        var dk = new Color(22, 82, 58);
        var crest = new Color(236, 74, 72);
        var bob = (f == 1 || f == 3) ? -1 : 0;
        var st = f == 1 ? -1 : (f == 3 ? 1 : 0);

        // Corpo escamoso robusto + patas
        DrawLeg(c, 10 + st, 22, 9 + st, 29, mid, dk);
        DrawLeg(c, 22 - st, 22, 23 - st, 29, mid, dk);
        c.FillEllipse(16, 21 + bob, 7.2f, 5.2f, mid);
        c.FillEllipse(15, 19 + bob, 5.2f, 2.8f, hi);
        c.FillEllipse(16, 23 + bob, 5.5f, 2.0f, dk);

        // 3 Pescoços e 3 Cabeças animadas independentemente!
        (int Hx, int Hy)[] heads =
        [
            (8, 10 + (f == 1 ? -1 : 1)),
            (16, 7 + bob),
            (24, 10 + (f == 3 ? -1 : 1))
        ];
        foreach (var (hx, hy) in heads)
        {
            DrawThickPx(c, 16, 18 + bob, hx, hy + 2, mid, hi);
            c.FillCircle(hx, hy, 2.8f, hi);
            c.SetPixel(hx, hy - 3, crest);
            if (dir != FacingDirection.North)
            {
                c.SetPixel(hx - 1, hy, new Color(255, 228, 56));
                c.SetPixel(hx + 1, hy, new Color(255, 228, 56));
                c.SetPixel(hx, hy + 2, Color.White);
            }
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 8. ENT (Árvore viva com raízes caminhando e copa frondosa!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelEnt(TibiaPixelCanvas c, FacingDirection dir, int f)
    {
        var barkHi = new Color(152, 106, 66);
        var barkMid = new Color(102, 68, 40);
        var barkDk = new Color(58, 38, 24);
        var leafHi = new Color(118, 214, 82);
        var leafMid = new Color(56, 146, 52);
        var leafDk = new Color(28, 86, 32);
        var bob = (f == 1 || f == 3) ? -1 : 0;
        var st = f == 1 ? -2 : (f == 3 ? 2 : 0);

        // Raízes-pernas caminhando
        DrawLeg(c, 12, 23, 10 + st, 29, barkMid, barkDk);
        DrawLeg(c, 20, 23, 22 - st, 29, barkMid, barkDk);

        // Tronco noduloso + braços de galhos
        c.FillRect(11, 13 + bob, 10, 12, barkMid);
        c.FillRect(12, 13 + bob, 3, 11, barkHi);
        c.FillRect(19, 13 + bob, 2, 11, barkDk);
        DrawThickPx(c, 11, 16 + bob, 5, 13 + st / 2, barkMid, barkHi);
        DrawThickPx(c, 21, 16 + bob, 27, 13 - st / 2, barkMid, barkDk);

        // Copa folhosa densa
        c.FillCircle(16, 9 + bob, 7.2f, leafMid);
        c.FillCircle(11, 10 + bob, 4.5f, leafMid);
        c.FillCircle(21, 10 + bob, 4.5f, leafDk);
        c.FillCircle(14, 7 + bob, 4.2f, leafHi);
        c.FillCircle(20, 7 + bob, 3.0f, leafHi);

        // Olhos brilhantes âmbar no tronco
        if (dir != FacingDirection.North)
        {
            var ex = dir == FacingDirection.East ? 1 : 0;
            c.SetPixel(13 + ex, 16 + bob, new Color(255, 216, 62));
            c.SetPixel(17 + ex, 16 + bob, new Color(255, 216, 62));
            c.FillRect(14 + ex, 19 + bob, 4, 2, barkDk);
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 9. GOLEM (Monólito de pedra esculpida com runas luminosas!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelGolem(TibiaPixelCanvas c, FacingDirection dir, int f)
    {
        var hi = new Color(188, 196, 210);
        var mid = new Color(122, 128, 144);
        var dk = new Color(68, 72, 86);
        var rune = new Color(96, 232, 255);
        var bob = (f == 1 || f == 3) ? -1 : 0;
        var st = f == 1 ? -2 : (f == 3 ? 2 : 0);

        // Pernas de rocha
        c.FillRect(10, 22 + Math.Min(0, st), 5, 7, dk); c.FillRect(10, 22 + Math.Min(0, st), 2, 6, mid);
        c.FillRect(17, 22 + Math.Min(0, -st), 5, 7, dk); c.FillRect(17, 22 + Math.Min(0, -st), 2, 6, mid);

        // Torso monolítico largo + ombreiras de pedra
        c.FillRect(9, 11 + bob, 14, 12, mid);
        c.FillRect(9, 11 + bob, 14, 3, hi);
        c.FillRect(20, 13 + bob, 3, 10, dk);
        // Punhos colossais
        c.FillRect(4, 13 + bob + st / 2, 5, 9, mid); c.FillRect(4, 13 + bob + st / 2, 2, 7, hi);
        c.FillRect(23, 13 + bob - st / 2, 5, 9, dk); c.FillRect(23, 13 + bob - st / 2, 2, 7, mid);

        // Cabeça incrustada + runa brilhante no peito
        c.FillRect(12, 6 + bob, 8, 6, mid);
        c.FillRect(12, 6 + bob, 8, 2, hi);
        if (dir != FacingDirection.North)
        {
            var ex = dir == FacingDirection.East ? 1 : 0;
            c.FillRect(14 + ex, 15 + bob, 4, 3, rune);
            c.SetPixel(14 + ex, 9 + bob, rune);
            c.SetPixel(17 + ex, 9 + bob, rune);
        }
        else
        {
            c.FillRect(14, 15 + bob, 4, 3, dk);
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 10. COGUMELO / MICONIDE (Chapéu roxo pintado + caule caminhando!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelMushroom(TibiaPixelCanvas c, FacingDirection dir, int f)
    {
        var capHi = new Color(224, 108, 248);
        var capMid = new Color(152, 52, 194);
        var capDk = new Color(86, 24, 118);
        var stemHi = new Color(246, 236, 206);
        var stemMid = new Color(204, 184, 146);
        var bob = (f == 1 || f == 3) ? -1 : 0;
        var st = f == 1 ? -1 : (f == 3 ? 1 : 0);

        // Pezinhos + Caule
        c.FillRect(12 + st, 25, 3, 4, stemMid);
        c.FillRect(17 - st, 25, 3, 4, stemMid);
        c.FillEllipse(16, 21 + bob, 4.5f, 5.2f, stemMid);
        c.FillEllipse(15, 20 + bob, 2.8f, 4.0f, stemHi);

        // Chapéu cogumelo largo com pintinhas brancas
        c.FillEllipse(16, 13 + bob, 9.8f, 5.8f, capMid);
        c.FillEllipse(15, 11 + bob, 7.2f, 3.2f, capHi);
        c.FillEllipse(16, 16 + bob, 8.5f, 1.8f, capDk);
        c.FillRect(11, 10 + bob, 2, 2, Color.White);
        c.FillRect(19, 9 + bob, 2, 2, Color.White);
        c.SetPixel(16, 13 + bob, Color.White);

        if (dir != FacingDirection.North)
        {
            var ex = dir == FacingDirection.East ? 1 : 0;
            c.SetPixel(14 + ex, 20 + bob, PxOutline);
            c.SetPixel(17 + ex, 20 + bob, PxOutline);
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 11. PLANTA CARNÍVORA (Caule com folhas + boca dentada abrindo/fechando!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelPlant(TibiaPixelCanvas c, FacingDirection dir, int f)
    {
        var leafHi = new Color(116, 224, 86);
        var leafMid = new Color(48, 152, 48);
        var leafDk = new Color(24, 86, 28);
        var podHi = new Color(246, 86, 118);
        var podMid = new Color(184, 34, 62);
        var bob = (f == 1 || f == 3) ? -1 : 0;

        // Folhas da base + caule grosso
        c.FillEllipse(10, 25, 5.5f, 2.2f, leafMid);
        c.FillEllipse(22, 25, 5.5f, 2.2f, leafDk);
        c.FillEllipse(16, 26, 4.5f, 2.4f, leafHi);
        DrawThickPx(c, 16, 26, 16, 15 + bob, leafMid, leafHi);

        // Cabeça carnívora com mandíbula animada
        c.FillCircle(16, 12 + bob, 6.2f, podMid);
        c.FillEllipse(15, 9 + bob, 4.5f, 2.4f, podHi);
        if (dir != FacingDirection.North)
        {
            var open = (f & 1) == 1 ? 3 : 1;
            var ox = dir == FacingDirection.East ? 2 : 0;
            c.FillRect(12 + ox, 11 + bob, 8, open + 2, new Color(56, 12, 22));
            for (var tx = 13 + ox; tx <= 18 + ox; tx += 2)
            {
                c.SetPixel(tx, 11 + bob, Color.White);
                c.SetPixel(tx, 12 + open + bob, Color.White);
            }
        }
        return true;
    }

    // -------------------------------------------------------------------------
    // 12. SALAMANDRA DE MAGMA / ESCORPIÃO DE FOGO (Fera vulcânica quadrúpede!)
    // -------------------------------------------------------------------------
    private static bool PaintPixelFireBeast(TibiaPixelCanvas c, FacingDirection dir, int f)
    {
        var rock = new Color(72, 42, 44);
        var rockDk = new Color(38, 22, 26);
        var magma = new Color(246, 108, 28);
        var glow = new Color(255, 224, 78);
        var bob = (f == 1 || f == 3) ? -1 : 0;
        var st = f == 1 ? -2 : (f == 3 ? 2 : 0);

        // Cauda erguida em chamas
        DrawThickPx(c, 9, 18 + bob, 5, 11 + (f & 1), magma, glow);
        c.FillCircle(5, 10 + (f & 1), 2.2f, glow);

        // Patas + corpo vulcânico blindado com veios de lava
        DrawLeg(c, 11 + st, 21, 10 + st, 28, rock, rockDk);
        DrawLeg(c, 21 - st, 21, 22 - st, 28, rock, rockDk);
        c.FillEllipse(16, 19 + bob, 7.2f, 4.4f, rock);
        c.FillEllipse(16, 17 + bob, 5.2f, 1.8f, magma);
        c.DrawLine(12, 17 + bob, 20, 17 + bob, glow);

        if (dir == FacingDirection.North)
        {
            c.FillCircle(16, 13 + bob, 3.6f, rock);
            c.SetPixel(16, 12 + bob, magma);
        }
        else if (dir == FacingDirection.East)
        {
            c.FillEllipse(23, 17 + bob, 4.2f, 3.0f, rock);
            c.SetPixel(25, 16 + bob, glow);
            c.SetPixel(26, 18 + bob, magma);
        }
        else // South
        {
            c.FillCircle(16, 15 + bob, 4.0f, rock);
            c.SetPixel(14, 15 + bob, glow);
            c.SetPixel(18, 15 + bob, glow);
            c.FillRect(15, 17 + bob, 2, 1, magma);
        }
        return true;
    }

    private static void DrawLeg(TibiaPixelCanvas c, int x0, int y0, int x1, int y1, Color mainCol, Color hiCol)
    {
        c.DrawLine(x0, y0, x1, y1, mainCol);
        c.DrawLine(x0 + 1, y0, x1 + 1, y1, hiCol);
    }

    private static void DrawThickPx(TibiaPixelCanvas c, int x0, int y0, int x1, int y1, Color colA, Color colB)
    {
        c.DrawLine(x0, y0, x1, y1, colA);
        c.DrawLine(x0, y0 + 1, x1, y1 + 1, colB);
        c.DrawLine(x0 + 1, y0, x1 + 1, y1, colB);
    }
}
