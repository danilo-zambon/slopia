using System.Globalization;
using Slopia.Content;
using Slopia.Contracts;

namespace Slopia.Simulation.Vfx;

public enum SkillVfxRenderPhase : byte
{
    Combined = 0,
    Projectile = 1,
    Impact = 2,
    AreaField = 3
}

public sealed record SynthesizedVfxSheet(int Width, int Height, int FrameSize, int FrameCount, byte[] RgbaPixels);

/// <summary>
/// Sintetizador RGBA 100% procedural e determinístico em Pixel Art no estilo do Tibia para efeitos visuais (VFX) de skills:
/// - Compartilhado entre Slopia.Client e ApprovalStudio.Web para garantir renderização idêntica pixel-a-pixel;
/// - Nunca acessa SpritePackLoader / PixelArt / otsp;
/// - Suporta sprites separados por fase (Projétil, Impacto e Área), paleta quantizada, múltiplas camadas temporizadas,
///   dithering Bayer 2x2 e contorno pixelado escuro de 1px característico da estética 2D do Tibia.
/// </summary>
public static class ProceduralSkillVfxSynthesizer
{
    public const int DefaultFrameSize = 64;
    private static readonly int[,] Bayer2x2 = { { 0, 2 }, { 3, 1 } };

    public static SynthesizedVfxSheet SynthesizeSheet(SkillVisualSpec spec, int frameSize = DefaultFrameSize) =>
        SynthesizePhaseSheet(spec, SkillVfxRenderPhase.Combined, frameSize);

    public static SynthesizedVfxSheet SynthesizeProjectileSheet(SkillVisualSpec spec, int frameSize = 32) =>
        SynthesizePhaseSheet(spec, SkillVfxRenderPhase.Projectile, frameSize);

    public static SynthesizedVfxSheet SynthesizeImpactSheet(SkillVisualSpec spec, int frameSize = DefaultFrameSize) =>
        SynthesizePhaseSheet(spec, SkillVfxRenderPhase.Impact, frameSize);

    public static SynthesizedVfxSheet SynthesizeAreaSheet(SkillVisualSpec spec, int frameSize = 32) =>
        SynthesizePhaseSheet(spec, SkillVfxRenderPhase.AreaField, frameSize);

    /// <summary>
    /// Efeito tile-a-tile no padrão clássico do guia de estilo:
    /// - Quadros 32×32, de 6 a 12 quadros, duração recomendada 75..100ms;
    /// - 100% quantizado na paleta mestra de 216 cores e sem anti-serrilhado contra transparência.
    /// </summary>
    public static SynthesizedVfxSheet SynthesizeTileVfxSheet(SkillVisualSpec spec)
    {
        var normalized = spec with
        {
            FrameCount = (byte)Math.Clamp((int)spec.FrameCount, 6, 12),
            FrameDurationMs = (ushort)Math.Clamp((int)spec.FrameDurationMs, 75, 100)
        };
        var sheet = SynthesizePhaseSheet(normalized, SkillVfxRenderPhase.Combined, frameSize: 32);
        SnapSheetToMasterPaletteNoAntiAlias(sheet.RgbaPixels);
        return sheet;
    }

    /// <summary>
    /// Projétil 32×32 orientado para qualquer uma das 8 direções discretas (N, NE, E, SE, S, SW, W, NW),
    /// quantizado na paleta mestra de 216 cores com contorno escuro de 1px e luz NW.
    /// </summary>
    public static SynthesizedVfxSheet SynthesizeDirectionalProjectileSheet(SkillVisualSpec spec, GridDirection direction)
    {
        const int size = 32;
        var frames = Math.Clamp((int)spec.FrameCount, 6, 12);
        var sheetW = size * frames;
        var pixels = new byte[sheetW * size * 4];
        var primary = ParseHexColor(spec.PrimaryColorHex, (244, 144, 56));
        var secondary = ParseHexColor(spec.SecondaryColorHex, (144, 56, 16));
        var accent = ParseHexColor(spec.AccentColorHex, (244, 244, 196));
        var outline = ParseHexColor(spec.OutlineColorHex, (16, 16, 16));

        var (dx, dy) = direction.ToDelta();
        var len = MathF.Sqrt((dx * dx) + (dy * dy));
        var ux = dx / Math.Max(1f, len);
        var uy = dy / Math.Max(1f, len);

        for (var f = 0; f < frames; f++)
        {
            var offsetX = f * size;
            var cx = 16f;
            var cy = 16f;
            var pulse = 1.0f + (0.15f * MathF.Sin(f * 1.1f));

            // Cauda para trás e ponta brilhante na direção do movimento
            for (var step = -8f; step <= 8f; step += 1.0f)
            {
                var px = cx + (ux * step);
                var py = cy + (uy * step);
                var frac = (step + 8f) / 16f;
                var col = frac > 0.72f ? accent : (frac > 0.35f ? primary : secondary);
                var rad = (1.3f + (frac * 2.1f)) * pulse;
                PlotPixelCircle(pixels, sheetW, offsetX, size, px, py, rad, col, 255, dither: false);
            }

            ApplyTibiaPixelArtOutlineAndQuantization(pixels, sheetW, offsetX, size, outline);
        }

        SnapSheetToMasterPaletteNoAntiAlias(pixels);
        return new SynthesizedVfxSheet(sheetW, size, size, frames, pixels);
    }

    private static void SnapSheetToMasterPaletteNoAntiAlias(byte[] rgba)
    {
        var palette = MasterPalette216.Instance;
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var a = rgba[i + 3];
            if (a < 120)
            {
                rgba[i] = rgba[i + 1] = rgba[i + 2] = rgba[i + 3] = 0;
                continue;
            }
            var snapped = palette.SnapNearest(rgba[i], rgba[i + 1], rgba[i + 2]);
            rgba[i] = snapped.R;
            rgba[i + 1] = snapped.G;
            rgba[i + 2] = snapped.B;
            rgba[i + 3] = 255;
        }
    }

    public static SynthesizedVfxSheet SynthesizePhaseSheet(
        SkillVisualSpec spec,
        SkillVfxRenderPhase phase,
        int frameSize = DefaultFrameSize)
    {
        var frames = Math.Clamp((int)spec.FrameCount, 4, 12);
        var sheetW = frameSize * frames;
        var sheetH = frameSize;
        var pixels = new byte[sheetW * sheetH * 4];

        var primary = ParseHexColor(spec.PrimaryColorHex, (110, 210, 255));
        var secondary = ParseHexColor(spec.SecondaryColorHex, (48, 90, 200));
        var accent = ParseHexColor(spec.AccentColorHex, (255, 255, 255));
        var outline = ParseHexColor(spec.OutlineColorHex, (20, 16, 28));

        var baseArchetype = phase switch
        {
            SkillVfxRenderPhase.Projectile => spec.ProjectileArchetype ?? spec.Archetype,
            SkillVfxRenderPhase.Impact => spec.ImpactArchetype ?? spec.Archetype,
            SkillVfxRenderPhase.AreaField => spec.AreaArchetype ?? spec.Archetype,
            _ => spec.Archetype
        };

        var totalAnimMs = Math.Max(120, frames * Math.Max(30, (int)spec.FrameDurationMs));

        for (var f = 0; f < frames; f++)
        {
            var t = frames > 1 ? f / (float)(frames - 1) : 0.5f;
            var currentMs = t * totalAnimMs;
            var offsetX = f * frameSize;

            PaintArchetypeGeometry(
                pixels,
                sheetW,
                offsetX,
                frameSize,
                baseArchetype,
                spec.Seed ^ ((int)phase * 7919),
                t,
                Math.Clamp(spec.Scale, 0.5f, 2.5f),
                primary,
                secondary,
                accent,
                alphaScale: 1.0f);

            if (spec.Layers is { Count: > 0 })
            {
                for (var li = 0; li < spec.Layers.Count; li++)
                {
                    var layer = spec.Layers[li];
                    if (currentMs < layer.DelayMs || currentMs > layer.DelayMs + Math.Max((ushort)50, layer.DurationMs))
                        continue;

                    var lt = Math.Clamp((currentMs - layer.DelayMs) / Math.Max(50f, layer.DurationMs), 0f, 1f);
                    var layerCol = ParseHexColor(layer.ColorHex, accent);
                    PaintArchetypeGeometry(
                        pixels,
                        sheetW,
                        offsetX,
                        frameSize,
                        layer.Archetype,
                        spec.Seed ^ ((li + 1) * 31337),
                        lt,
                        Math.Clamp(spec.Scale * layer.ScaleMultiplier, 0.4f, 2.8f),
                        layerCol,
                        secondary,
                        accent,
                        alphaScale: layer.Alpha / 255f);
                }
            }

            ApplyTibiaPixelArtOutlineAndQuantization(pixels, sheetW, offsetX, frameSize, outline);
        }

        return new SynthesizedVfxSheet(sheetW, sheetH, frameSize, frames, pixels);
    }

    private static void PaintArchetypeGeometry(
        byte[] sheet,
        int sheetWidth,
        int offsetX,
        int size,
        ProceduralVfxArchetype archetype,
        int seed,
        float t,
        float scale,
        (byte R, byte G, byte B) primary,
        (byte R, byte G, byte B) secondary,
        (byte R, byte G, byte B) accent,
        float alphaScale)
    {
        var rng = new DeterministicRng(unchecked((ulong)seed ^ 0xA57F91UL));
        var cx = size * 0.5f;
        var cy = size * 0.5f;
        var pulse = (0.72f + (MathF.Sin(t * MathF.PI) * 0.35f)) * Math.Clamp(scale, 0.6f, 1.5f);

        PlotPixelCircle(sheet, sheetWidth, offsetX, size, cx, cy, size * 0.34f * pulse, secondary, (byte)(90 * alphaScale), dither: true);

        switch (archetype)
        {
            case ProceduralVfxArchetype.SlashArc:
            {
                var startA = -1.5f + (t * 0.7f);
                var endA = startA + 2.2f;
                var radius = size * 0.30f * Math.Clamp(scale, 0.7f, 1.3f);
                for (var a = startA; a <= endA; a += 0.05f)
                {
                    var frac = (a - startA) / (endA - startA);
                    var px = cx + (MathF.Cos(a) * radius);
                    var py = cy + (MathF.Sin(a) * radius * 0.85f);
                    var col = frac > 0.68f ? accent : (frac > 0.35f ? primary : secondary);
                    PlotPixelCircle(sheet, sheetWidth, offsetX, size, px, py, 2.0f + (MathF.Sin(frac * MathF.PI) * 2.2f), col, (byte)(245 * alphaScale), dither: false);
                }
                break;
            }

            case ProceduralVfxArchetype.PiercingLance:
            case ProceduralVfxArchetype.EnergyBeam:
            {
                var len = size * 0.36f;
                for (var s = -len; s <= len; s += 1.0f)
                {
                    var norm = (s + len) / (2 * len);
                    var px = cx + (s * 0.75f);
                    var py = cy - (s * 0.55f);
                    PlotPixelCircle(sheet, sheetWidth, offsetX, size, px, py, 3.4f * pulse, secondary, (byte)(180 * alphaScale), dither: true);
                    PlotPixelCircle(sheet, sheetWidth, offsetX, size, px, py, 1.8f, norm > 0.72f ? accent : primary, (byte)(250 * alphaScale), dither: false);
                }
                break;
            }

            case ProceduralVfxArchetype.LightningChain:
            {
                var prevX = cx - (size * 0.32f);
                var prevY = cy + (size * 0.24f);
                for (var seg = 1; seg <= 6; seg++)
                {
                    var frac = seg / 6f;
                    var jitter = (float)((rng.NextDouble01() - 0.5) * size * 0.22f);
                    var nx = (cx - size * 0.32f) + (frac * size * 0.64f);
                    var ny = (cy + size * 0.24f) - (frac * size * 0.48f) + (seg < 6 ? jitter : 0f);
                    PlotPixelLine(sheet, sheetWidth, offsetX, size, prevX, prevY, nx, ny, seg % 2 == 0 ? accent : primary, (byte)(250 * alphaScale));
                    prevX = nx;
                    prevY = ny;
                }
                break;
            }

            case ProceduralVfxArchetype.DomainBarrier:
            case ProceduralVfxArchetype.RunicSeal:
            case ProceduralVfxArchetype.ExpandingWave:
            {
                var ringR = size * (0.16f + (t * 0.24f));
                for (var a = 0f; a < MathF.PI * 2f; a += 0.06f)
                {
                    var px = cx + (MathF.Cos(a) * ringR);
                    var py = cy + (MathF.Sin(a) * ringR);
                    PlotPixelCircle(sheet, sheetWidth, offsetX, size, px, py, 2.2f, primary, (byte)(235 * alphaScale), dither: false);
                }
                PlotPixelCircle(sheet, sheetWidth, offsetX, size, cx, cy, 4.8f * pulse, accent, (byte)(240 * alphaScale), dither: false);
                break;
            }

            default:
            {
                var rays = archetype == ProceduralVfxArchetype.CrystalShards ? 8 : 6;
                var rot = t * MathF.PI;
                for (var i = 0; i < rays; i++)
                {
                    var a = rot + (i * MathF.PI * 2f / rays);
                    for (var r = 2f; r <= size * 0.30f * pulse; r += 2.0f)
                    {
                        var px = cx + (MathF.Cos(a) * r);
                        var py = cy + (MathF.Sin(a) * r);
                        PlotPixelCircle(sheet, sheetWidth, offsetX, size, px, py, 2.0f, r > size * 0.19f ? accent : primary, (byte)(235 * alphaScale), dither: false);
                    }
                }
                PlotPixelCircle(sheet, sheetWidth, offsetX, size, cx, cy, 5.0f * pulse, secondary, (byte)(245 * alphaScale), dither: false);
                break;
            }
        }

        for (var p = 0; p < 8; p++)
        {
            var baseAngle = (float)(rng.NextDouble01() * Math.PI * 2.0);
            var orbitR = 6f + (float)(rng.NextDouble01() * (size * 0.25f));
            var angle = baseAngle + (t * 2.4f);
            var px = cx + (MathF.Cos(angle) * orbitR);
            var py = cy + (MathF.Sin(angle) * orbitR);
            PlotPixelCircle(sheet, sheetWidth, offsetX, size, px, py, 1.4f, accent, (byte)(230 * alphaScale), dither: false);
        }
    }

    private static void PlotPixelLine(
        byte[] sheet,
        int sheetWidth,
        int offsetX,
        int cellSize,
        float x0,
        float y0,
        float x1,
        float y1,
        (byte R, byte G, byte B) col,
        byte alpha)
    {
        var steps = Math.Max(2, (int)MathF.Ceiling(MathF.Max(MathF.Abs(x1 - x0), MathF.Abs(y1 - y0))));
        for (var i = 0; i <= steps; i++)
        {
            var f = i / (float)steps;
            PlotPixelCircle(sheet, sheetWidth, offsetX, cellSize, x0 + (x1 - x0) * f, y0 + (y1 - y0) * f, 1.6f, col, alpha, dither: false);
        }
    }

    private static void PlotPixelCircle(
        byte[] sheet,
        int sheetWidth,
        int offsetX,
        int cellSize,
        float cx,
        float cy,
        float radius,
        (byte R, byte G, byte B) color,
        byte alpha,
        bool dither)
    {
        if (radius <= 0.2f || alpha == 0)
            return;

        var minX = Math.Max(2, (int)MathF.Floor(cx - radius));
        var maxX = Math.Min(cellSize - 3, (int)MathF.Ceiling(cx + radius));
        var minY = Math.Max(2, (int)MathF.Floor(cy - radius));
        var maxY = Math.Min(cellSize - 3, (int)MathF.Ceiling(cy + radius));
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

                if (dither)
                {
                    var norm = 1.0f - (dSq / rSq);
                    var threshold = (Bayer2x2[y & 1, x & 1] + 0.5f) / 4.0f;
                    if (norm < threshold)
                        continue;
                }

                var idx = ((y * sheetWidth) + (offsetX + x)) * 4;
                sheet[idx] = color.R;
                sheet[idx + 1] = color.G;
                sheet[idx + 2] = color.B;
                sheet[idx + 3] = Math.Max(sheet[idx + 3], alpha);
            }
        }
    }

    private static void ApplyTibiaPixelArtOutlineAndQuantization(
        byte[] sheet,
        int sheetWidth,
        int offsetX,
        int cellSize,
        (byte R, byte G, byte B) outline)
    {
        var outlineMask = new bool[cellSize * cellSize];

        for (var y = 1; y < cellSize - 1; y++)
        {
            for (var x = 1; x < cellSize - 1; x++)
            {
                var idx = ((y * sheetWidth) + (offsetX + x)) * 4;
                if (sheet[idx + 3] >= 120)
                {
                    sheet[idx] = (byte)((sheet[idx] / 24) * 24);
                    sheet[idx + 1] = (byte)((sheet[idx + 1] / 24) * 24);
                    sheet[idx + 2] = (byte)((sheet[idx + 2] / 24) * 24);
                    continue;
                }

                var up = (((y - 1) * sheetWidth) + (offsetX + x)) * 4;
                var dn = (((y + 1) * sheetWidth) + (offsetX + x)) * 4;
                var lf = ((y * sheetWidth) + (offsetX + x - 1)) * 4;
                var rt = ((y * sheetWidth) + (offsetX + x + 1)) * 4;

                if (sheet[up + 3] >= 140 || sheet[dn + 3] >= 140 || sheet[lf + 3] >= 140 || sheet[rt + 3] >= 140)
                    outlineMask[(y * cellSize) + x] = true;
            }
        }

        for (var y = 1; y < cellSize - 1; y++)
        {
            for (var x = 1; x < cellSize - 1; x++)
            {
                if (!outlineMask[(y * cellSize) + x])
                    continue;
                var idx = ((y * sheetWidth) + (offsetX + x)) * 4;
                sheet[idx] = outline.R;
                sheet[idx + 1] = outline.G;
                sheet[idx + 2] = outline.B;
                sheet[idx + 3] = 240;
            }
        }
    }

    private static (byte R, byte G, byte B) ParseHexColor(string? hex, (byte R, byte G, byte B) fallback)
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
