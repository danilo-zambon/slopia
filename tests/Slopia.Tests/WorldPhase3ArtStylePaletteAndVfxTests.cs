using System.Text.Json;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation.Vfx;
using Xunit;

namespace Slopia.Tests;

public sealed class WorldPhase3ArtStylePaletteAndVfxTests
{
    [Fact]
    public void Master_Palette_Has_216_Unique_Colors_And_Validator_Rejects_OutOfPalette_Or_AntiAlias()
    {
        var palette = MasterPalette216.Instance;
        Assert.Equal(216, palette.Colors.Count);
        Assert.Equal(216, palette.Colors.Distinct().Count());

        // Sprite válido 32×32 com cores da paleta e alpha binário (0 ou 255)
        var validRgba = new byte[32 * 32 * 4];
        var c = palette.Colors[42];
        for (var i = 0; i < 32 * 32; i++)
        {
            validRgba[i * 4] = c.R;
            validRgba[i * 4 + 1] = c.G;
            validRgba[i * 4 + 2] = c.B;
            validRgba[i * 4 + 3] = 255;
        }
        var ok = ArtStyleValidator.ValidateSpriteRgba("valid_tile", 32, 32, validRgba, palette);
        Assert.True(ok.Passed, string.Join("; ", ok.Errors));

        // Sprite com pixel fora da paleta e pixel semitransparente (anti-aliasing) deve ser rejeitado!
        validRgba[0] = 123;
        validRgba[1] = 77;
        validRgba[2] = 91;
        validRgba[3] = 128;
        var fail = ArtStyleValidator.ValidateSpriteRgba("bad_tile", 32, 32, validRgba, palette);
        Assert.False(fail.Passed);
        Assert.True(fail.OutOfPalettePixels >= 1);
        Assert.True(fail.SemiTransparentEdgePixels >= 1);
    }

    [Fact]
    public void Tile_Vfx_32x32_And_8_Direction_Projectiles_Pass_Strict_Palette_And_Zero_AntiAlias()
    {
        var spec = new SkillVisualSpec(
            Archetype: ProceduralVfxArchetype.SlashArc,
            PrimaryColorHex: "#F49038",
            SecondaryColorHex: "#903810",
            AccentColorHex: "#F4F4C4",
            FrameCount: 8,
            FrameDurationMs: 85,
            Scale: 1.1f,
            Seed: 777);

        var tileVfx = ProceduralSkillVfxSynthesizer.SynthesizeTileVfxSheet(spec);
        Assert.Equal(32, tileVfx.FrameSize);
        Assert.InRange(tileVfx.FrameCount, 6, 12);
        var vfxReport = ArtStyleValidator.ValidateSpriteRgba("tile_vfx_32", tileVfx.Width, tileVfx.Height, tileVfx.RgbaPixels);
        Assert.True(vfxReport.Passed, string.Join("; ", vfxReport.Errors));

        foreach (var dir in Enum.GetValues<GridDirection>())
        {
            var proj = ProceduralSkillVfxSynthesizer.SynthesizeDirectionalProjectileSheet(spec, dir);
            Assert.Equal(32, proj.FrameSize);
            var projReport = ArtStyleValidator.ValidateSpriteRgba($"proj_{dir}", proj.Width, proj.Height, proj.RgbaPixels);
            Assert.True(projReport.Passed, string.Join("; ", projReport.Errors));
        }

        // Verifica manifesto de proveniência do repositório
        var manifestPath = Path.Combine(FindRepoRoot(), "data", "art", "provenance_manifest.json");
        var entries = JsonSerializer.Deserialize<List<ArtProvenanceEntry>>(File.ReadAllText(manifestPath), ContentBundleCompiler.JsonOptions)!;
        Assert.Empty(ArtStyleValidator.ValidateProvenanceManifest(entries));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Slopia.sln")))
                return dir.FullName;
        }
        throw new DirectoryNotFoundException("Slopia.sln não localizado.");
    }
}
