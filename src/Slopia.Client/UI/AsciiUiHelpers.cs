using System.Text;
using SadConsole;
using SadRogue.Primitives;
using SadConsoleCanvas = SadConsole.Console;

namespace Slopia.Client.UI;

/// <summary>
/// Utilitários ASCII/CP437 para renderização consistente na fonte padrão do SadConsole em Windows e Linux.
/// </summary>
public static class AsciiUiHelpers
{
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
        var bg = fillBg ?? Color.Black;
        for (var row = y; row < y + height; row++)
        {
            for (var col = x; col < x + width; col++)
            {
                var isTop = row == y;
                var isBottom = row == y + height - 1;
                var isLeft = col == x;
                var isRight = col == x + width - 1;

                if ((isTop || isBottom) && (isLeft || isRight))
                {
                    console.SetGlyph(col, row, '+', borderColor, bg);
                }
                else if (isTop || isBottom)
                {
                    console.SetGlyph(col, row, '-', borderColor, bg);
                }
                else if (isLeft || isRight)
                {
                    console.SetGlyph(col, row, '|', borderColor, bg);
                }
                else
                {
                    console.SetGlyph(col, row, ' ', Color.White, bg);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(title) && width > 6)
        {
            var safeTitle = ToSafeAscii($" {title} ");
            if (safeTitle.Length > width - 4)
                safeTitle = safeTitle[..(width - 4)];
            console.Print(x + 2, y, safeTitle, borderColor, bg);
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

        console.SetGlyph(x, y, '[', Color.Gray, Color.Black);
        for (var i = 0; i < barWidth; i++)
        {
            var ch = i < filled ? '#' : '-';
            var fg = i < filled ? fillColor : emptyColor;
            console.SetGlyph(x + 1 + i, y, ch, fg, Color.Black);
        }
        console.SetGlyph(x + 1 + barWidth, y, ']', Color.Gray, Color.Black);
    }

    public static string Truncate(string text, int maxLen)
    {
        var safe = ToSafeAscii(text);
        if (safe.Length <= maxLen)
            return safe;
        return maxLen > 3 ? safe[..(maxLen - 3)] + "..." : safe[..maxLen];
    }
}
