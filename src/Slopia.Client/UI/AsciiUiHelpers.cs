using System.Text;
using SadConsole;
using SadRogue.Primitives;
using SadConsoleCanvas = SadConsole.Console;

namespace Slopia.Client.UI;

/// <summary>
/// Utilitários CP437 / Caves of Qud para molduras ornamentadas (╔══╡ TÍTULO ╞══╗),
/// barras suaves em blocos (█▓▒░) e botões interativos com hover para mouse em Windows e Linux.
/// </summary>
public static class AsciiUiHelpers
{
    // Glifos CP437 autênticos da fonte padrão IBM_8x16 do SadConsole
    public const int GlyphTopLeft = 201;      // ╔
    public const int GlyphTopRight = 187;     // ╗
    public const int GlyphBottomLeft = 200;   // ╚
    public const int GlyphBottomRight = 188;  // ╝
    public const int GlyphHoriz = 205;        // ═
    public const int GlyphVert = 186;         // ║
    public const int GlyphTitleLeft = 181;    // ╡
    public const int GlyphTitleRight = 198;   // ╞
    public const int GlyphSepHoriz = 196;     // ─
    public const int GlyphBlockFull = 219;    // █
    public const int GlyphBlockMed = 177;     // ▒
    public const int GlyphBlockLight = 176;   // ░
    public const int GlyphBullet = 7;         // •

    public static string ToSafeAscii(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var sb = new StringBuilder(input.Length);
        foreach (var c in input)
        {
            sb.Append(c switch
            {
                'á' or 'à' or 'â' or 'ã' => 'a',
                'Á' or 'À' or 'Â' or 'Ã' => 'A',
                'é' or 'ê' => 'e',
                'É' or 'Ê' => 'E',
                'í' => 'i',
                'Í' => 'I',
                'ó' or 'ô' or 'õ' => 'o',
                'Ó' or 'Ô' or 'Õ' => 'O',
                'ú' => 'u',
                'Ú' => 'U',
                'ç' => 'c',
                'Ç' => 'C',
                '⚔' => 'X',
                'Ω' => 'O',
                '—' or '–' => '-',
                _ when c >= 32 && c <= 126 => c,
                _ => ' '
            });
        }

        return sb.ToString();
    }

    public static void DrawBox(
        SadConsoleCanvas console,
        int x,
        int y,
        int width,
        int height,
        string? title,
        Color borderColor,
        Color? fillBg = null)
    {
        var bg = fillBg ?? QudTheme.PanelBg;
        for (var row = y; row < y + height; row++)
        {
            for (var col = x; col < x + width; col++)
            {
                var isTop = row == y;
                var isBottom = row == y + height - 1;
                var isLeft = col == x;
                var isRight = col == x + width - 1;

                if (isTop && isLeft)
                    console.SetGlyph(col, row, GlyphTopLeft, borderColor, bg);
                else if (isTop && isRight)
                    console.SetGlyph(col, row, GlyphTopRight, borderColor, bg);
                else if (isBottom && isLeft)
                    console.SetGlyph(col, row, GlyphBottomLeft, borderColor, bg);
                else if (isBottom && isRight)
                    console.SetGlyph(col, row, GlyphBottomRight, borderColor, bg);
                else if (isTop || isBottom)
                    console.SetGlyph(col, row, GlyphHoriz, borderColor, bg);
                else if (isLeft || isRight)
                    console.SetGlyph(col, row, GlyphVert, borderColor, bg);
                else
                    console.SetGlyph(col, row, ' ', QudTheme.TextPrimary, bg);
            }
        }

        if (!string.IsNullOrWhiteSpace(title) && width > 8)
        {
            var maxTitle = width - 6;
            var safeTitle = ToSafeAscii(title.Trim());
            if (safeTitle.Length > maxTitle)
                safeTitle = safeTitle[..maxTitle];

            var startX = x + 2;
            console.SetGlyph(startX, y, GlyphTitleLeft, borderColor, bg);
            console.Print(startX + 1, y, $" {safeTitle} ", QudTheme.AccentGold, QudTheme.HeaderBg);
            console.SetGlyph(startX + safeTitle.Length + 3, y, GlyphTitleRight, borderColor, bg);
        }
    }

    public static void DrawDivider(SadConsoleCanvas console, int x, int y, int width, Color? color = null)
    {
        var fg = color ?? QudTheme.BorderTeal;
        for (var i = 0; i < width; i++)
        {
            console.SetGlyph(x + i, y, GlyphSepHoriz, fg, QudTheme.PanelBg);
        }
    }

    public static void DrawBar(
        SadConsoleCanvas console,
        int x,
        int y,
        int barWidth,
        int current,
        int max,
        Color fillColor,
        Color emptyColor)
    {
        var ratio = max <= 0 ? 0.0 : Math.Clamp((double)current / max, 0.0, 1.0);
        var filled = (int)Math.Round(ratio * barWidth);

        console.SetGlyph(x, y, '[', QudTheme.BorderTeal, QudTheme.PanelBg);
        for (var i = 0; i < barWidth; i++)
        {
            var glyph = i < filled ? GlyphBlockFull : GlyphBlockLight;
            var fg = i < filled ? fillColor : emptyColor;
            console.SetGlyph(x + 1 + i, y, glyph, fg, QudTheme.VoidBg);
        }
        console.SetGlyph(x + 1 + barWidth, y, ']', QudTheme.BorderTeal, QudTheme.PanelBg);
    }

    public static void DrawButton(
        SadConsoleCanvas console,
        int x,
        int y,
        string label,
        Color fg,
        bool isHovered,
        bool isActive = false,
        int? fixedWidth = null)
    {
        var text = $" {ToSafeAscii(label)} ";
        if (fixedWidth.HasValue && text.Length < fixedWidth.Value)
            text = text.PadRight(fixedWidth.Value);
        else if (fixedWidth.HasValue && text.Length > fixedWidth.Value)
            text = text[..fixedWidth.Value];

        var bg = isHovered ? QudTheme.HoverBg : (isActive ? QudTheme.SelectedBg : QudTheme.HeaderBg);
        var textFg = isHovered ? QudTheme.AccentGold : fg;
        console.Print(x, y, text, textFg, bg);
    }

    public static void DrawCompactBar(
        SadConsoleCanvas console,
        int x,
        int y,
        int barWidth,
        double current,
        double max,
        Color fillColor,
        Color emptyColor,
        Color bgColor)
    {
        var ratio = max <= 0 ? 0.0 : Math.Clamp(current / max, 0.0, 1.0);
        var exactFilled = ratio * barWidth;
        var fullCells = (int)Math.Floor(exactFilled);
        var frac = exactFilled - fullCells;

        console.SetGlyph(x, y, '[', QudTheme.BorderTeal, bgColor);
        for (var i = 0; i < barWidth; i++)
        {
            int glyph;
            Color fg;
            if (i < fullCells)
            {
                glyph = GlyphBlockFull;
                fg = fillColor;
            }
            else if (i == fullCells && frac >= 0.35)
            {
                glyph = GlyphBlockMed;
                fg = fillColor;
            }
            else
            {
                glyph = GlyphBlockLight;
                fg = emptyColor;
            }
            console.SetGlyph(x + 1 + i, y, glyph, fg, QudTheme.VoidBg);
        }
        console.SetGlyph(x + 1 + barWidth, y, ']', QudTheme.BorderTeal, bgColor);
    }

    public static List<string> WrapText(string? text, int maxWidth, int maxLines = 20)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(text) || maxWidth <= 1)
            return lines;

        var rawParagraphs = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawPara in rawParagraphs)
        {
            var para = ToSafeAscii(rawPara).Trim();
            if (para.Length == 0)
                continue;
            var pos = 0;
            while (pos < para.Length && lines.Count < maxLines)
            {
                var remaining = para.Length - pos;
                if (remaining <= maxWidth)
                {
                    lines.Add(para[pos..]);
                    break;
                }

                var cut = para.LastIndexOf(' ', pos + maxWidth, Math.Min(maxWidth, remaining));
                if (cut <= pos)
                {
                    lines.Add(para.Substring(pos, maxWidth));
                    pos += maxWidth;
                }
                else
                {
                    lines.Add(para[pos..cut].TrimEnd());
                    pos = cut + 1;
                }
            }
            if (lines.Count >= maxLines)
                break;
        }
        return lines;
    }

    public static int PrintWrapped(
        SadConsoleCanvas console,
        int x,
        int y,
        int maxWidth,
        int maxLines,
        string? text,
        Color fg,
        Color bg)
    {
        var lines = WrapText(text, maxWidth, maxLines);
        for (var i = 0; i < lines.Count; i++)
        {
            console.Print(x, y + i, lines[i].PadRight(maxWidth), fg, bg);
        }
        return lines.Count;
    }

    public static string Truncate(string text, int maxLen)
    {
        var safe = ToSafeAscii(text);
        if (safe.Length <= maxLen)
            return safe;
        return maxLen > 3 ? safe[..(maxLen - 3)] + "..." : safe[..maxLen];
    }
}
