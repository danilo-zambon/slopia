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
        var hasTitle = !string.IsNullOrWhiteSpace(title) && width > 6;
        var recessed = fillBg.HasValue && fillBg.Value == QudTheme.VoidBg;

        // Delega a moldura 3D chanfrada de pedra/granito estilo Tibia diretamente para a GPU (ZERO ASCII CP437!)
        Slopia.Client.Graphics.TibiaUiChromeRenderer.Active?.AddBox(x, y, width, height, borderColor, hasTitle, recessed);

        // Limpa células para fundo transparente deixando apenas o texto nítido sobre o cromo GPU estilo Tibia
        for (var row = y; row < y + height; row++)
        {
            for (var col = x; col < x + width; col++)
            {
                console.SetGlyph(col, row, ' ', QudTheme.TextPrimary, Color.Transparent);
            }
        }

        if (hasTitle)
        {
            var maxTitle = width - 4;
            var safeTitle = ToSafeAscii(title!.Trim());
            if (safeTitle.Length > maxTitle)
                safeTitle = safeTitle[..maxTitle];

            var startX = x + Math.Max(2, (width - safeTitle.Length) / 2);
            console.Print(startX, y, safeTitle, QudTheme.TextPrimary, Color.Transparent);
        }
    }

    public static void DrawDivider(SadConsoleCanvas console, int x, int y, int width, Color? color = null)
    {
        Slopia.Client.Graphics.TibiaUiChromeRenderer.Active?.AddDivider(x, y, width);
        for (var i = 0; i < width; i++)
        {
            console.SetGlyph(x + i, y, ' ', QudTheme.TextPrimary, Color.Transparent);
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
        var ratio = max <= 0 ? 0f : Math.Clamp((float)current / max, 0f, 1f);
        var totalW = barWidth + 2;
        Slopia.Client.Graphics.TibiaUiChromeRenderer.Active?.AddBar(x, y, totalW, ratio, fillColor);
        for (var i = 0; i < totalW; i++)
        {
            console.SetGlyph(x + i, y, ' ', QudTheme.TextPrimary, Color.Transparent);
        }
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
        var clean = ToSafeAscii(label).Trim();
        var w = fixedWidth ?? (clean.Length + 2);
        if (clean.Length > Math.Max(1, w - 2))
            clean = clean[..Math.Max(1, w - 2)];

        Slopia.Client.Graphics.TibiaUiChromeRenderer.Active?.AddButton(x, y, w, 1, isHovered, isActive, fg);

        for (var i = 0; i < w; i++)
            console.SetGlyph(x + i, y, ' ', fg, Color.Transparent);

        var padLeft = Math.Max(0, (w - clean.Length) / 2);
        var textFg = isHovered ? QudTheme.AccentGold : (isActive ? Color.White : fg);
        console.Print(x + padLeft, y, clean, textFg, Color.Transparent);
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
        var ratio = max <= 0 ? 0f : Math.Clamp((float)(current / max), 0f, 1f);
        var totalW = barWidth + 2;
        Slopia.Client.Graphics.TibiaUiChromeRenderer.Active?.AddBar(x, y, totalW, ratio, fillColor);
        for (var i = 0; i < totalW; i++)
        {
            console.SetGlyph(x + i, y, ' ', QudTheme.TextPrimary, Color.Transparent);
        }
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
