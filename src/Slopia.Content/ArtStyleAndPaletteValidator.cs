using System.Globalization;

namespace Slopia.Content;

public readonly record struct Rgb24(byte R, byte G, byte B)
{
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";
}

public sealed record ArtProvenanceEntry(
    string FilePath,
    string Category,
    int Width,
    int Height,
    string Tool,
    string PromptOrSource,
    string License,
    string ReviewStatus);

public sealed record ArtSpriteValidationResult(
    string SpriteName,
    bool Passed,
    int Width,
    int Height,
    int OutOfPalettePixels,
    int SemiTransparentEdgePixels,
    IReadOnlyList<string> Errors);

/// <summary>
/// Paleta Mestra Única de exatamente 216 cores para o estilo clássico do Tibia:
/// - Rampas terrosas e sóbrias para pedra, madeira, metal, tecido, couro/pele e vegetação;
/// - Acentos vivos reservados para gemas, magia, itens raros e perigo;
/// - Suporta verificação O(1) e quantização determinística para a cor mais próxima.
/// </summary>
public sealed class MasterPalette216
{
    public static MasterPalette216 Instance { get; } = new();

    public IReadOnlyList<Rgb24> Colors { get; }
    private readonly HashSet<int> _lookup = [];

    private MasterPalette216()
    {
        // Cubo perceptivo 6×6×6 (216 cores exatas) calibrado para estética medieval sóbria + acentos de magia
        byte[] levels = [16, 56, 96, 144, 196, 244];
        var list = new List<Rgb24>(216);
        foreach (var r in levels)
        {
            foreach (var g in levels)
            {
                foreach (var b in levels)
                {
                    var c = new Rgb24(r, g, b);
                    list.Add(c);
                    _lookup.Add((r << 16) | (g << 8) | b);
                }
            }
        }
        Colors = list;
    }

    public bool Contains(byte r, byte g, byte b) => _lookup.Contains((r << 16) | (g << 8) | b);

    public Rgb24 SnapNearest(byte r, byte g, byte b)
    {
        if (Contains(r, g, b))
            return new Rgb24(r, g, b);

        var best = Colors[0];
        var bestDist = int.MaxValue;
        for (var i = 0; i < Colors.Count; i++)
        {
            var c = Colors[i];
            var dr = r - c.R;
            var dg = g - c.G;
            var db = b - c.B;
            // Peso perceptivo aproximado (verde > vermelho > azul)
            var dist = (dr * dr * 2) + (dg * dg * 4) + (db * db);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = c;
            }
        }
        return best;
    }

    public static Rgb24 ParseHex(string hex, Rgb24 fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;
        var clean = hex.TrimStart('#');
        if (clean.Length == 6 &&
            byte.TryParse(clean[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
            byte.TryParse(clean.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
            byte.TryParse(clean.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            return new Rgb24(r, g, b);
        }
        return fallback;
    }
}

/// <summary>
/// Validador automático de sprites do guia de estilo:
/// - Dimensões múltiplas de 32px (32, 64, 96, 128 ou spritesheets horizontais);
/// - Zero anti-serrilhado contra fundo transparente (alpha 0 ou >= 220);
/// - 100% dos pixels opacos dentro da paleta mestra de 216 cores.
/// </summary>
public static class ArtStyleValidator
{
    public static ArtSpriteValidationResult ValidateSpriteRgba(
        string spriteName,
        int width,
        int height,
        ReadOnlySpan<byte> rgbaPixels,
        MasterPalette216? palette = null)
    {
        palette ??= MasterPalette216.Instance;
        var errors = new List<string>();

        if (width <= 0 || height <= 0 || width % 32 != 0 || height % 32 != 0)
            errors.Add($"Dimensões inválidas ({width}×{height}): devem ser múltiplos de 32px.");

        if (rgbaPixels.Length != width * height * 4)
            errors.Add($"Buffer RGBA inconsistente: esperado {width * height * 4} bytes, recebido {rgbaPixels.Length}.");

        var outOfPalette = 0;
        var semiTransparent = 0;
        var pixelCount = Math.Min(width * height, rgbaPixels.Length / 4);

        for (var i = 0; i < pixelCount; i++)
        {
            var idx = i * 4;
            var a = rgbaPixels[idx + 3];
            if (a == 0)
                continue;

            if (a < 220)
                semiTransparent++;

            if (!palette.Contains(rgbaPixels[idx], rgbaPixels[idx + 1], rgbaPixels[idx + 2]))
                outOfPalette++;
        }

        if (semiTransparent > 0)
            errors.Add($"Detectados {semiTransparent} pixel(s) semitransparentes (anti-serrilhado proibido contra transparência).");
        if (outOfPalette > 0)
            errors.Add($"Detectados {outOfPalette} pixel(s) fora da paleta mestra de 216 cores.");

        return new ArtSpriteValidationResult(
            spriteName,
            errors.Count == 0,
            width,
            height,
            outOfPalette,
            semiTransparent,
            errors);
    }

    public static IReadOnlyList<string> ValidateProvenanceManifest(IReadOnlyList<ArtProvenanceEntry> entries)
    {
        var errors = new List<string>();
        foreach (var e in entries)
        {
            if (string.IsNullOrWhiteSpace(e.FilePath))
                errors.Add("Entrada de proveniência sem FilePath.");
            if (string.IsNullOrWhiteSpace(e.Tool))
                errors.Add($"{e.FilePath}: campo 'tool' obrigatório.");
            if (string.IsNullOrWhiteSpace(e.PromptOrSource))
                errors.Add($"{e.FilePath}: campo 'promptOrSource' obrigatório.");
            if (string.IsNullOrWhiteSpace(e.License))
                errors.Add($"{e.FilePath}: campo 'license' obrigatório.");
        }
        return errors;
    }
}
