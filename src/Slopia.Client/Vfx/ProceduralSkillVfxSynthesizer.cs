using System.Globalization;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Client.Vfx;

public sealed record SynthesizedVfxSheet(int Width, int Height, int FrameSize, int FrameCount, byte[] RgbaPixels);

/// <summary>
/// Sintetizador RGBA 100% procedural e determinístico exclusivo para os efeitos visuais (VFX) de habilidades.
/// Nunca acessa SpritePackLoader / PixelArt / otsp — todos os 12 arquétipos visuais são gerados matematicamente.
/// </summary>
public static class ProceduralSkillVfxSynthesizer
{
    public const int DefaultFrameSize = 64;

    public static SynthesizedVfxSheet SynthesizeSheet(SkillVisualSpec spec, int frameSize = DefaultFrameSize)
    {
        var frames = Math.Clamp((int)spec.FrameCount, 4, 12);
        var sheetW = frameSize * frames;
        var sheetH = frameSize;
        var pixels = new byte[sheetW * sheetH * 4];

        var primary = ParseHexColor(spec.PrimaryColorHex, (110, 210, 255));
        var secondary = ParseHexColor(spec.SecondaryColorHex, (48, 90, 200));
        var accent = ParseHexColor(spec.AccentColorHex, (255, 255, 255));

        for (var f = 0; f < frames; f++)
        {
            var t = frames > 1 ? f / (float)(frames - 1) : 0.5f;
            PaintFrame(pixels, sheetW, f * frameSize, frameSize, spec, t, primary, secondary, accent);
        }

        return new SynthesizedVfxSheet(sheetW, sheetH, frameSize, frames, pixels);
    }

    private static void PaintFrame(
        byte[] sheet,
        int sheetWidth,
        int offsetX,
        int size,
        SkillVisualSpec spec,
        float t,
        (byte R, byte G, byte B) primary,
        (byte R, byte G, byte B) secondary,
        (byte R, byte G, byte B) accent)
    {
        var rng = new DeterministicRng(unchecked((ulong)spec.Seed ^ 0xA57F91UL));
        var cx = size * 0.5f;
        var cy = size * 0.5f;
        var pulse = 0.72f + (MathF.Sin(t * MathF.PI) * 0.35f);

        // 1. Halo atmosférico suave
        PlotSoftCircle(sheet, sheetWidth, offsetX, size, cx, cy, size * 0.38f * pulse, primary, alpha: 64);

        // 2. Geometria principal por arquétipo
        switch (spec.Archetype)
        {
            case ProceduralVfxArchetype.SlashArc:
            {
                var startA = -1.5f + (t * 0.7f);
                var endA = startA + 2.2f;
                var radius = size * 0.31f;
                for (var a = startA; a <= endA; a += 0.04f)
                {
                    var frac = (a - startA) / (endA - startA);
                    var px = cx + (MathF.Cos(a) * radius);
                    var py = cy + (MathF.Sin(a) * radius * 0.85f);
                    var col = frac > 0.68f ? accent : (frac > 0.35f ? primary : secondary);
                    PlotSoftCircle(sheet, sheetWidth, offsetX, size, px, py, 2.2f + (MathF.Sin(frac * MathF.PI) * 2.4f), col, 235);
                }
                break;
            }

            case ProceduralVfxArchetype.PiercingLance:
            case ProceduralVfxArchetype.EnergyBeam:
            {
                var len = size * 0.38f;
                for (var s = -len; s <= len; s += 1.0f)
                {
                    var norm = (s + len) / (2 * len);
                    var px = cx + (s * 0.75f);
                    var py = cy - (s * 0.55f);
                    PlotSoftCircle(sheet, sheetWidth, offsetX, size, px, py, 3.8f * pulse, secondary, 150);
                    PlotSoftCircle(sheet, sheetWidth, offsetX, size, px, py, 1.9f, norm > 0.75f ? accent : primary, 245);
                }
                break;
            }

            case ProceduralVfxArchetype.DomainBarrier:
            case ProceduralVfxArchetype.RunicSeal:
            case ProceduralVfxArchetype.ExpandingWave:
            {
                var ringR = size * (0.16f + (t * 0.26f));
                for (var a = 0f; a < MathF.PI * 2f; a += 0.05f)
                {
                    var px = cx + (MathF.Cos(a) * ringR);
                    var py = cy + (MathF.Sin(a) * ringR);
                    PlotSoftCircle(sheet, sheetWidth, offsetX, size, px, py, 2.4f, primary, 220);
                }
                PlotSoftCircle(sheet, sheetWidth, offsetX, size, cx, cy, 5.5f * pulse, accent, 230);
                break;
            }

            default:
            {
                var rays = 6;
                var rot = t * MathF.PI;
                for (var i = 0; i < rays; i++)
                {
                    var a = rot + (i * MathF.PI * 2f / rays);
                    for (var r = 2f; r <= size * 0.32f * pulse; r += 2.0f)
                    {
                        var px = cx + (MathF.Cos(a) * r);
                        var py = cy + (MathF.Sin(a) * r);
                        PlotSoftCircle(sheet, sheetWidth, offsetX, size, px, py, 2.1f, r > size * 0.2f ? accent : primary, 215);
                    }
                }
                PlotSoftCircle(sheet, sheetWidth, offsetX, size, cx, cy, 6.0f * pulse, secondary, 240);
                break;
            }
        }

        // 3. Partículas orbitais determinísticas
        for (var p = 0; p < 8; p++)
        {
            var baseAngle = (float)(rng.NextDouble01() * Math.PI * 2.0);
            var orbitR = 7f + (float)(rng.NextDouble01() * (size * 0.26f));
            var angle = baseAngle + (t * 2.4f);
            var px = cx + (MathF.Cos(angle) * orbitR);
            var py = cy + (MathF.Sin(angle) * orbitR);
            PlotSoftCircle(sheet, sheetWidth, offsetX, size, px, py, 1.5f, accent, 210);
        }
    }

    private static void PlotSoftCircle(
        byte[] sheet,
        int sheetWidth,
        int offsetX,
        int cellSize,
        float cx,
        float cy,
        float radius,
        (byte R, byte G, byte B) color,
        byte alpha)
    {
        if (radius <= 0.2f)
            return;

        var minX = Math.Max(1, (int)MathF.Floor(cx - radius));
        var maxX = Math.Min(cellSize - 2, (int)MathF.Ceiling(cx + radius));
        var minY = Math.Max(1, (int)MathF.Floor(cy - radius));
        var maxY = Math.Min(cellSize - 2, (int)MathF.Ceiling(cy + radius));
        var rSq = radius * radius;

        for (var y = minY; y <= maxY; y++)
        {
            var dy = y - cy;
            for (var x = minX; x <= maxX; x++)
            {
                var dx = x - cx;
                var dSq = (dx * dx) + (dy * dy);
                if (dSq > rSq)
                    continue;

                var falloff = 1.0f - (dSq / rSq);
                var srcA = (int)(alpha * falloff);
                if (srcA <= 0)
                    continue;

                var idx = ((y * sheetWidth) + (offsetX + x)) * 4;
                var dstA = sheet[idx + 3];
                var outA = Math.Min(255, srcA + ((dstA * (255 - srcA)) / 255));
                if (outA <= 0)
                    continue;

                sheet[idx] = (byte)Math.Clamp(((color.R * srcA) + (sheet[idx] * dstA * (255 - srcA) / 255)) / outA, 0, 255);
                sheet[idx + 1] = (byte)Math.Clamp(((color.G * srcA) + (sheet[idx + 1] * dstA * (255 - srcA) / 255)) / outA, 0, 255);
                sheet[idx + 2] = (byte)Math.Clamp(((color.B * srcA) + (sheet[idx + 2] * dstA * (255 - srcA) / 255)) / outA, 0, 255);
                sheet[idx + 3] = (byte)outA;
            }
        }
    }

    private static (byte R, byte G, byte B) ParseHexColor(string hex, (byte R, byte G, byte B) fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;

        var clean = hex.TrimStart('#');
        if (clean.Length == 6 &&
            byte.TryParse(clean[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
            byte.TryParse(clean.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
            byte.TryParse(clean.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            return (r, g, b);
        }

        return fallback;
    }
}
