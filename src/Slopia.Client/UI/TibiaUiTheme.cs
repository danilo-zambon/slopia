using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Client.Graphics;

namespace Slopia.Client.UI;

/// <summary>
/// Tema visual fiel ao cliente clássico do Tibia (molduras cinza-pedra com chanfro 3D Win32/Tibia,
/// slots afundados, barras de título das janelinhas laterais, barras clássicas de Vida/Mana e abas de console).
/// </summary>
public static class TibiaUiTheme
{
    // Paleta autêntica do cliente clássico do Tibia
    public static readonly Color ChromeBg = new(65, 65, 65);
    public static readonly Color ChromeGrainDark = new(56, 56, 56);
    public static readonly Color PanelBg = new(72, 72, 72);
    public static readonly Color TitleBarBg = new(50, 50, 50);
    public static readonly Color TitleBarHighlight = new(96, 96, 96);
    public static readonly Color SunkenBg = new(34, 34, 34);
    public static readonly Color SlotBg = new(44, 44, 44);
    public static readonly Color SlotHoverBg = new(58, 58, 58);

    public static readonly Color BevelOuterBlack = new(22, 22, 22);
    public static readonly Color BevelLight = new(126, 126, 126);
    public static readonly Color BevelLightBright = new(156, 156, 156);
    public static readonly Color BevelShadow = new(38, 38, 38);

    public static readonly Color ButtonFace = new(78, 78, 78);
    public static readonly Color ButtonHover = new(94, 94, 94);
    public static readonly Color ButtonPressed = new(52, 52, 52);

    public static readonly Color TextPrimary = new(224, 224, 224);
    public static readonly Color TextMuted = new(175, 175, 175);
    public static readonly Color TextTitle = new(216, 216, 216);
    public static readonly Color TextGold = new(238, 214, 124);

    public static readonly Color HpBarBase = new(216, 54, 54);
    public static readonly Color HpBarSheen = new(244, 108, 108);
    public static readonly Color HpBarShade = new(142, 26, 26);

    public static readonly Color ManaBarBase = new(60, 92, 216);
    public static readonly Color ManaBarSheen = new(112, 140, 244);
    public static readonly Color ManaBarShade = new(32, 50, 134);

    public static void DrawStoneBackdrop(SpriteBatch sb, GpuSpriteCache sprites, Rectangle rect)
    {
        sb.Draw(sprites.WhitePixel, rect, ChromeBg);
        // Textura sutil de pedra horizontal estilo fundo do cliente Tibia
        for (var y = rect.Y; y < rect.Bottom; y += 4)
            sb.Draw(sprites.WhitePixel, new Rectangle(rect.X, y, rect.Width, 1), ChromeGrainDark);
        DrawRaisedBevel(sb, sprites, rect, bright: false);
    }

    public static void DrawRaisedPanel(SpriteBatch sb, GpuSpriteCache sprites, Rectangle rect, Color? fill = null, Color? accentBorder = null)
    {
        sb.Draw(sprites.WhitePixel, rect, fill ?? PanelBg);
        DrawRaisedBevel(sb, sprites, rect, bright: false);
        if (accentBorder.HasValue)
            DrawInnerOutline(sb, sprites, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), accentBorder.Value);
    }

    public static void DrawSunkenBox(SpriteBatch sb, GpuSpriteCache sprites, Rectangle rect, Color? fill = null, Color? accentBorder = null)
    {
        sb.Draw(sprites.WhitePixel, rect, fill ?? SunkenBg);
        DrawSunkenBevel(sb, sprites, rect);
        if (accentBorder.HasValue)
            DrawInnerOutline(sb, sprites, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), accentBorder.Value);
    }

    public static void DrawSlot(SpriteBatch sb, GpuSpriteCache sprites, Rectangle rect, bool hovered = false, Color? highlightBorder = null)
    {
        sb.Draw(sprites.WhitePixel, rect, hovered ? SlotHoverBg : SlotBg);
        DrawSunkenBevel(sb, sprites, rect);
        if (highlightBorder.HasValue)
            DrawInnerOutline(sb, sprites, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), highlightBorder.Value);
    }

    public static void DrawRaisedBevel(SpriteBatch sb, GpuSpriteCache sprites, Rectangle r, bool bright)
    {
        if (r.Width < 4 || r.Height < 4) return;
        var light = bright ? BevelLightBright : BevelLight;
        // Borda externa preta 1px
        DrawInnerOutline(sb, sprites, r, BevelOuterBlack);
        // Chanfro 3D interno (luz topo/esquerda, sombra base/direita)
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, 1), light);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X + 1, r.Y + 1, 1, r.Height - 2), light);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X + 1, r.Bottom - 2, r.Width - 2, 1), BevelShadow);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.Right - 2, r.Y + 1, 1, r.Height - 2), BevelShadow);
    }

    public static void DrawSunkenBevel(SpriteBatch sb, GpuSpriteCache sprites, Rectangle r)
    {
        if (r.Width < 4 || r.Height < 4) return;
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X, r.Y, r.Width, 1), BevelOuterBlack);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X, r.Y, 1, r.Height), BevelOuterBlack);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, 1), BevelShadow);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X + 1, r.Y + 1, 1, r.Height - 2), BevelShadow);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X, r.Bottom - 1, r.Width, 1), BevelLight);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.Right - 1, r.Y, 1, r.Height), BevelLight);
    }

    public static void DrawInnerOutline(SpriteBatch sb, GpuSpriteCache sprites, Rectangle r, Color col)
    {
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X, r.Y, r.Width, 1), col);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X, r.Bottom - 1, r.Width, 1), col);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.X, r.Y, 1, r.Height), col);
        sb.Draw(sprites.WhitePixel, new Rectangle(r.Right - 1, r.Y, 1, r.Height), col);
    }

    /// <summary>
    /// Botão clássico 3D do Tibia: levantado normalmente, afundado quando ativo/pressionado.
    /// </summary>
    public static void DrawTibiaButton(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        Rectangle rect,
        string label,
        bool active,
        bool hovered,
        Color? activeFill = null,
        Color? textColor = null,
        int scale = 1)
    {
        var fill = active
            ? (activeFill ?? ButtonPressed)
            : (hovered ? ButtonHover : ButtonFace);
        sb.Draw(sprites.WhitePixel, rect, fill);
        if (active)
            DrawSunkenBevel(sb, sprites, rect);
        else
            DrawRaisedBevel(sb, sprites, rect, bright: hovered);

        var tw = font.MeasureWidth(label, scale);
        var lh = font.LineHeight(scale);
        var ox = active ? 1 : 0;
        var oy = active ? 1 : 0;
        var tx = rect.X + Math.Max(3, (rect.Width - tw) / 2) + ox;
        var ty = rect.Y + Math.Max(2, (rect.Height - lh) / 2) + oy;
        font.DrawOutlined(sb, label, tx, ty, textColor ?? (active ? Color.White : TextPrimary), scale: scale);
    }

    /// <summary>
    /// Janelinha lateral clássica do Tibia (Battle, Backpack, Inventory, Minimap) com barra de título chanfrada e botões decorativos [-][x].
    /// </summary>
    public static Rectangle DrawMiniWindow(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        Rectangle rect,
        string title)
    {
        DrawRaisedPanel(sb, sprites, rect, PanelBg);
        var titleRect = new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, 18);
        sb.Draw(sprites.WhitePixel, titleRect, TitleBarBg);
        sb.Draw(sprites.WhitePixel, new Rectangle(titleRect.X, titleRect.Y, titleRect.Width, 1), TitleBarHighlight);
        sb.Draw(sprites.WhitePixel, new Rectangle(titleRect.X, titleRect.Bottom - 1, titleRect.Width, 1), BevelOuterBlack);
        font.DrawOutlined(sb, title, titleRect.X + 6, titleRect.Y + 4, TextTitle, scale: 1);

        // Ícones clássicos [-] e [x] no canto direito da barra de título da janelinha
        var closeMini = new Rectangle(titleRect.Right - 14, titleRect.Y + 3, 12, 12);
        var minMini = new Rectangle(closeMini.X - 14, titleRect.Y + 3, 12, 12);
        DrawRaisedPanel(sb, sprites, minMini, ButtonFace);
        sb.Draw(sprites.WhitePixel, new Rectangle(minMini.X + 3, minMini.Y + 6, 6, 2), TextPrimary);
        DrawRaisedPanel(sb, sprites, closeMini, ButtonFace);
        sb.Draw(sprites.WhitePixel, new Rectangle(closeMini.X + 3, closeMini.Y + 3, 6, 6), new Color(185, 85, 85));

        return new Rectangle(rect.X + 4, titleRect.Bottom + 3, rect.Width - 8, rect.Bottom - titleRect.Bottom - 7);
    }

    /// <summary>
    /// Janela modal clássica estilo Tibia (Options, NPC Trade, Automático, Login) com moldura pedra-cinza chanfrada.
    /// </summary>
    public static void DrawDialogWindow(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        Rectangle rect,
        string title,
        int titleScale = 2)
    {
        DrawStoneBackdrop(sb, sprites, rect);
        var titleH = titleScale >= 2 ? 32 : 22;
        var titleRect = new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, titleH);
        sb.Draw(sprites.WhitePixel, titleRect, TitleBarBg);
        sb.Draw(sprites.WhitePixel, new Rectangle(titleRect.X, titleRect.Y, titleRect.Width, 1), TitleBarHighlight);
        sb.Draw(sprites.WhitePixel, new Rectangle(titleRect.X, titleRect.Bottom - 1, titleRect.Width, 1), BevelOuterBlack);
        font.DrawOutlined(sb, title, titleRect.X + 12, titleRect.Y + ((titleH - font.LineHeight(titleScale)) / 2), TextGold, scale: titleScale);
    }

    /// <summary>
    /// Barra clássica de Vida ou Mana do Tibia (ícone de coração/gota à esquerda + barra chanfrada com brilho superior).
    /// </summary>
    public static void DrawVitalBar(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        Rectangle rect,
        float pct,
        bool isHp,
        string label)
    {
        // Ícone pixelado clássico à esquerda (coração vermelho ou gota azul)
        var iconBox = new Rectangle(rect.X, rect.Y, rect.Height, rect.Height);
        DrawSunkenBox(sb, sprites, iconBox, SunkenBg);
        var cx = iconBox.X + (iconBox.Width / 2);
        var cy = iconBox.Y + (iconBox.Height / 2);
        if (isHp)
        {
            sb.Draw(sprites.WhitePixel, new Rectangle(cx - 5, cy - 3, 4, 4), HpBarBase);
            sb.Draw(sprites.WhitePixel, new Rectangle(cx + 1, cy - 3, 4, 4), HpBarBase);
            sb.Draw(sprites.WhitePixel, new Rectangle(cx - 4, cy - 1, 8, 4), HpBarBase);
            sb.Draw(sprites.WhitePixel, new Rectangle(cx - 2, cy + 3, 4, 2), HpBarShade);
            sb.Draw(sprites.WhitePixel, new Rectangle(cx - 4, cy - 2, 2, 2), HpBarSheen);
        }
        else
        {
            sb.Draw(sprites.WhitePixel, new Rectangle(cx - 1, cy - 5, 2, 2), ManaBarSheen);
            sb.Draw(sprites.WhitePixel, new Rectangle(cx - 3, cy - 3, 6, 4), ManaBarBase);
            sb.Draw(sprites.WhitePixel, new Rectangle(cx - 4, cy + 1, 8, 3), ManaBarBase);
            sb.Draw(sprites.WhitePixel, new Rectangle(cx - 2, cy + 4, 4, 2), ManaBarShade);
            sb.Draw(sprites.WhitePixel, new Rectangle(cx - 2, cy - 2, 2, 2), ManaBarSheen);
        }

        var barRect = new Rectangle(iconBox.Right + 3, rect.Y, rect.Width - iconBox.Width - 3, rect.Height);
        DrawSunkenBox(sb, sprites, barRect, new Color(24, 24, 24));
        var innerW = Math.Max(0, barRect.Width - 4);
        var innerH = Math.Max(1, barRect.Height - 4);
        var fillW = (int)MathF.Round(innerW * Math.Clamp(pct, 0f, 1f));
        if (fillW > 0)
        {
            var baseCol = isHp ? HpBarBase : ManaBarBase;
            var sheenCol = isHp ? HpBarSheen : ManaBarSheen;
            var shadeCol = isHp ? HpBarShade : ManaBarShade;
            sb.Draw(sprites.WhitePixel, new Rectangle(barRect.X + 2, barRect.Y + 2, fillW, innerH), baseCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(barRect.X + 2, barRect.Y + 2, fillW, 2), sheenCol);
            sb.Draw(sprites.WhitePixel, new Rectangle(barRect.X + 2, barRect.Bottom - 4, fillW, 2), shadeCol);
        }

        var tw = font.MeasureWidth(label, 1);
        font.DrawOutlined(sb, label, barRect.X + Math.Max(4, (barRect.Width - tw) / 2), barRect.Y + Math.Max(2, (barRect.Height - font.LineHeight(1)) / 2), Color.White, scale: 1);
    }

    public static void DrawTooltipBox(SpriteBatch sb, GpuSpriteCache sprites, Rectangle rect, Color? accentBorder = null)
    {
        sb.Draw(sprites.WhitePixel, rect, new Color(28, 28, 28, 248));
        DrawInnerOutline(sb, sprites, rect, BevelOuterBlack);
        DrawInnerOutline(sb, sprites, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2), accentBorder ?? BevelLight);
    }
}
