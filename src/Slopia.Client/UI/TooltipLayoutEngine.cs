using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Slopia.Client.Graphics;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Client.UI;

public readonly record struct TooltipTextSpan(string Text, Color Color, int GapBeforePx = 0, bool IsDivider = false);

public readonly record struct PositionedTooltipLine(
    string Text,
    Color Color,
    int X,
    int Y,
    int PixelWidth,
    int PixelHeight,
    bool IsDivider = false);

public sealed record ComputedTooltipLayout(
    Rectangle Box,
    Rectangle? IconRect,
    IReadOnlyList<PositionedTooltipLine> HeaderLines,
    IReadOnlyList<PositionedTooltipLine> BodyLines,
    int InnerPaddingPx);

/// <summary>
/// Motor único e determinístico de layout de tooltips no hover (Buffs/Passivas, Relíquias do Porão, Skills e Itens).
/// Garante matematicamente que NENHUMA linha ultrapasse a caixa horizontal ou verticalmente em nenhum tamanho de fonte
/// (Pequeno, Médio ou Grande) nem vaze fora da tela.
/// </summary>
public static class TooltipLayoutEngine
{
    public const int DefaultPadding = 10;

    /// <summary>
    /// Largura real em pixels de um texto desenhado com TibiaMiniFont.DrawOutlined (incluindo largura do glifo e contorno 1px).
    /// </summary>
    public static int MeasureOutlinedTextWidth(string text, int scale = 1)
    {
        if (string.IsNullOrEmpty(text))
            return 0;
        var (drawW, _, stepX, _, off) = TibiaMiniFont.GetEffectiveMetrics(scale);
        var len = text.Length;
        return ((len - 1) * stepX) + drawW + (off * 2);
    }

    public static ComputedTooltipLayout ComputeLayout(
        IReadOnlyList<TooltipTextSpan> headerSpans,
        IReadOnlyList<TooltipTextSpan> bodySpans,
        Point mousePos,
        int viewportW,
        int viewportH,
        int preferredWidth = 380,
        int minWidth = 260,
        int maxWidth = 480,
        bool hasLeftIcon = false,
        bool preferLeftOfCursor = false,
        bool preferAboveCursor = false)
    {
        var (drawW, drawH, stepX, baseLineH, off) = TibiaMiniFont.GetEffectiveMetrics(scale: 1);
        var lineH = Math.Max(drawH + 4, baseLineH + 3);
        const int pad = DefaultPadding;
        const int iconSize = 42;
        const int iconGap = 8;

        var safeMaxW = Math.Clamp(Math.Min(maxWidth, viewportW - 16), Math.Min(minWidth, Math.Max(160, viewportW - 16)), Math.Max(160, viewportW - 16));
        var boxW = Math.Clamp(preferredWidth, Math.Min(minWidth, safeMaxW), safeMaxW);
        var bodyTextMaxW = Math.Max(80, boxW - (pad * 2));
        var headerTextMaxW = hasLeftIcon
            ? Math.Max(80, boxW - (pad * 2) - iconSize - iconGap)
            : bodyTextMaxW;

        // Quebra cada span garantindo que MeasureOutlinedTextWidth(line) <= maxW
        var wrappedHeader = WrapSpans(headerSpans, headerTextMaxW, stepX, drawW, off);
        var wrappedBody = WrapSpans(bodySpans, bodyTextMaxW, stepX, drawW, off);

        // Calcula altura exata sem cortes
        var headerTextH = MeasureSpansHeight(wrappedHeader, lineH);
        var headerBlockH = hasLeftIcon ? Math.Max(iconSize, headerTextH) : headerTextH;
        var bodyBlockH = MeasureSpansHeight(wrappedBody, lineH);
        var sepBetweenHeaderAndBody = (headerBlockH > 0 && bodyBlockH > 0) ? 8 : 0;

        var rawH = (pad * 2) + headerBlockH + sepBetweenHeaderAndBody + bodyBlockH;
        var boxH = Math.Min(Math.Max(40, viewportH - 16), rawH);

        // Posicionamento seguro sempre dentro do viewport
        var bx = preferLeftOfCursor ? mousePos.X - boxW - 14 : mousePos.X + 16;
        if (bx + boxW > viewportW - 8)
            bx = preferLeftOfCursor ? viewportW - boxW - 8 : mousePos.X - boxW - 14;
        bx = Math.Clamp(bx, 8, Math.Max(8, viewportW - boxW - 8));

        var by = preferAboveCursor ? mousePos.Y - boxH - 12 : mousePos.Y + 18;
        if (preferAboveCursor && by < 8)
            by = mousePos.Y + 20;
        if (by + boxH > viewportH - 8)
            by = mousePos.Y - boxH - 12;
        by = Math.Clamp(by, 8, Math.Max(8, viewportH - boxH - 8));

        var box = new Rectangle(bx, by, boxW, boxH);
        Rectangle? iconRect = hasLeftIcon ? new Rectangle(bx + pad, by + pad, iconSize, iconSize) : null;
        var maxBottomY = box.Bottom - pad;

        var positionedHeader = new List<PositionedTooltipLine>(wrappedHeader.Count);
        var hx = hasLeftIcon ? (bx + pad + iconSize + iconGap) : (bx + pad);
        var hy = by + pad;
        foreach (var sp in wrappedHeader)
        {
            hy += sp.GapBeforePx;
            if (sp.IsDivider)
            {
                if (hy + 2 <= maxBottomY)
                    positionedHeader.Add(new PositionedTooltipLine(string.Empty, sp.Color, hx, hy, headerTextMaxW, 1, IsDivider: true));
                hy += 4;
                continue;
            }
            if (hy + drawH > maxBottomY)
                break;
            positionedHeader.Add(new PositionedTooltipLine(sp.Text, sp.Color, hx, hy, MeasureOutlinedTextWidth(sp.Text, 1), drawH));
            hy += lineH;
        }

        var positionedBody = new List<PositionedTooltipLine>(wrappedBody.Count);
        var cy = by + pad + headerBlockH + sepBetweenHeaderAndBody;
        var cx = bx + pad;
        foreach (var sp in wrappedBody)
        {
            cy += sp.GapBeforePx;
            if (sp.IsDivider)
            {
                if (cy + 2 <= maxBottomY)
                    positionedBody.Add(new PositionedTooltipLine(string.Empty, sp.Color, cx, cy, bodyTextMaxW, 1, IsDivider: true));
                cy += 4;
                continue;
            }
            if (cy + drawH > maxBottomY)
                break;
            positionedBody.Add(new PositionedTooltipLine(sp.Text, sp.Color, cx, cy, MeasureOutlinedTextWidth(sp.Text, 1), drawH));
            cy += lineH;
        }

        return new ComputedTooltipLayout(box, iconRect, positionedHeader, positionedBody, pad);
    }

    public static void DrawLayout(
        SpriteBatch sb,
        TibiaMiniFont font,
        GpuSpriteCache sprites,
        ComputedTooltipLayout layout,
        Color borderColor,
        Action<Rectangle>? drawLeftIcon = null)
    {
        TibiaUiTheme.DrawTooltipBox(sb, sprites, layout.Box, borderColor);
        if (layout.IconRect is { } iconRect && drawLeftIcon is not null)
        {
            TibiaUiTheme.DrawTooltipBox(sb, sprites, iconRect, borderColor);
            drawLeftIcon(iconRect);
        }

        foreach (var line in layout.HeaderLines)
        {
            if (line.IsDivider)
                sb.Draw(sprites.WhitePixel, new Rectangle(line.X, line.Y, line.PixelWidth, 1), line.Color);
            else
                font.DrawOutlined(sb, line.Text, line.X, line.Y, line.Color, scale: 1);
        }

        foreach (var line in layout.BodyLines)
        {
            if (line.IsDivider)
                sb.Draw(sprites.WhitePixel, new Rectangle(line.X, line.Y, line.PixelWidth, 1), line.Color);
            else
                font.DrawOutlined(sb, line.Text, line.X, line.Y, line.Color, scale: 1);
        }
    }

    public static ComputedTooltipLayout BuildActiveEffectTooltipLayout(
        ClientActiveEffectView eff,
        ImmutableWorldContent content,
        double nowSec,
        Point mousePos,
        int viewportW,
        int viewportH)
    {
        var accent = NpcShopModalController.ParseHexColor(eff.Wire.AccentColorHex, new Color(56, 189, 248));
        var catLabel = eff.Wire.Category switch
        {
            1 => "PASSIVA PERMANENTE",
            2 => "ATIVA PASSIVA (LIGADA)",
            _ => "BUFF ATIVO"
        };
        var timeLine = eff.IsTimed
            ? $"Tempo restante: {eff.GetRemainingSec(nowSec):0.0}s / {eff.TotalDurationSec:0.0}s"
            : (eff.Wire.Category == 2 ? "Duracao: Ativa enquanto ligada (Ligar/Desligar)" : "Duracao: Permanente (sem custo)");

        var header = new List<TooltipTextSpan>
        {
            new(eff.Wire.Title, accent),
            new($"[{catLabel}]", new Color(255, 224, 140)),
            new(timeLine, eff.IsTimed ? new Color(135, 240, 175) : new Color(165, 215, 255))
        };

        var body = new List<TooltipTextSpan>
        {
            new(string.Empty, new Color(accent.R, accent.G, accent.B, (byte)95), IsDivider: true),
            new(eff.Wire.Details, Color.White, GapBeforePx: 2)
        };

        if (!string.IsNullOrWhiteSpace(eff.Wire.IconSkillId) &&
            content.Skills.TryGetValue(eff.Wire.IconSkillId, out var sk))
        {
            var desc = content.Glossary.Resolve(sk.DescriptionKey);
            if (!string.IsNullOrWhiteSpace(desc) && !string.Equals(desc, eff.Wire.Details, StringComparison.OrdinalIgnoreCase))
                body.Add(new(desc, new Color(185, 200, 220), GapBeforePx: 6));
        }

        return ComputeLayout(header, body, mousePos, viewportW, viewportH, preferredWidth: 360, minWidth: 260, maxWidth: 440, hasLeftIcon: false, preferLeftOfCursor: false, preferAboveCursor: false);
    }

    public static ComputedTooltipLayout? BuildPoraoRelicTooltipLayout(
        PoraoRelicWireEntry entry,
        int slotIndex,
        int totalRelicsCount,
        sbyte nextReplaceSlotIndex,
        ImmutableWorldContent content,
        Point mousePos,
        int viewportW,
        int viewportH)
    {
        if (!content.PoraoRelics.TryGetValue(entry.RelicId, out var def))
            return null;

        var name = content.Glossary.Resolve(def.NameKey);
        var desc = content.Glossary.Resolve(def.DescriptionKey);
        var stars = new string('*', Math.Clamp(def.Quality, 1, 4));
        var qualLabel = $"Qualidade {def.Quality}/4 [{stars}] | Slot #{slotIndex + 1}/20";
        var nextLine = totalRelicsCount >= 20 && nextReplaceSlotIndex == slotIndex
            ? "Proximo item a ser substituido na fila FIFO (30s)."
            : "Clique para selecionar como alvo do Dado D6.";

        var header = new List<TooltipTextSpan>
        {
            new(entry.GlitchSeed != 0 ? $"{name} [GLITCH]" : name, entry.GlitchSeed != 0 ? new Color(0, 255, 190) : TibiaUiTheme.TextGold),
            new(qualLabel, new Color(175, 210, 255))
        };

        var body = new List<TooltipTextSpan>();
        if (entry.GlitchSeed != 0)
            body.Add(new("CORROMPIDO (TMTRAINER): gera mutacoes caoticas extras!", new Color(255, 120, 235)));
        body.Add(new(desc, Color.White, GapBeforePx: entry.GlitchSeed != 0 ? 4 : 0));
        body.Add(new(nextLine, new Color(250, 195, 110), GapBeforePx: 5));

        return ComputeLayout(header, body, mousePos, viewportW, viewportH, preferredWidth: 380, minWidth: 260, maxWidth: 440, hasLeftIcon: false, preferLeftOfCursor: true, preferAboveCursor: false);
    }

    private static List<TooltipTextSpan> WrapSpans(
        IReadOnlyList<TooltipTextSpan> spans,
        int maxW,
        int stepX,
        int drawW,
        int outlineOff)
    {
        var result = new List<TooltipTextSpan>(spans.Count * 2);
        // Subtrai folga para largura real do último glifo + contorno 2*off garantindo ZERO estouro na borda direita
        var effectiveMaxW = Math.Max(stepX * 4, maxW - Math.Max(0, drawW - stepX) - (outlineOff * 2) - 2);
        foreach (var sp in spans)
        {
            if (sp.IsDivider)
            {
                result.Add(sp);
                continue;
            }
            var lines = SkillTreePresentationHelper.WrapLinesByCharWidth(sp.Text, effectiveMaxW, stepX);
            for (var i = 0; i < lines.Count; i++)
            {
                var ln = lines[i];
                // Guarda extra caso algum caractere cause 1-2px acima de maxW
                while (ln.Length > 1 && MeasureOutlinedTextWidth(ln, 1) > maxW)
                    ln = ln[..^1];
                result.Add(new TooltipTextSpan(ln, sp.Color, i == 0 ? sp.GapBeforePx : 0));
            }
        }
        return result;
    }

    private static int MeasureSpansHeight(IReadOnlyList<TooltipTextSpan> spans, int lineH)
    {
        var h = 0;
        for (var i = 0; i < spans.Count; i++)
        {
            h += spans[i].GapBeforePx;
            h += spans[i].IsDivider ? 4 : lineH;
        }
        return h;
    }
}
