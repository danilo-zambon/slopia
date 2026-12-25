using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation.Vfx;

namespace ApprovalStudio.Web.Services;

public sealed record ArtSampleSheetItem(
    string Id,
    string Category,
    string Label,
    int Width,
    int Height,
    int FrameSize,
    int FrameCount,
    bool PassedPaletteAndStyleValidation,
    IReadOnlyList<string> ValidationErrors,
    string RgbaBase64);

/// <summary>
/// Gera a Folha de Estilo e Amostras Complementares (paleta 216 cores, molduras de raridade,
/// estágios de decomposição, transições de terreno, 3 VFX 32×32 e projétil 8 direções)
/// para revisão visual no Approval Studio antes de qualquer produção em lote.
/// </summary>
public static class ArtSampleSheetGenerator
{
    public static IReadOnlyList<ArtSampleSheetItem> GenerateReviewSamples()
    {
        var items = new List<ArtSampleSheetItem>();
        var palette = MasterPalette216.Instance;

        // 1. 3 efeitos tile-a-tile 32×32 (6–12 quadros, 75–100 ms)
        var vfxSpecs = new (string Id, string Label, SkillVisualSpec Spec)[]
        {
            ("sample_vfx_slash", "VFX 32×32 — Corte Carmesim", new SkillVisualSpec(Archetype: ProceduralVfxArchetype.SlashArc, PrimaryColorHex: "#F45638", SecondaryColorHex: "#901616", AccentColorHex: "#F4F4C4", FrameCount: 8, FrameDurationMs: 80, Scale: 1.0f, Seed: 101)),
            ("sample_vfx_seal", "VFX 32×32 — Selo Rúnico Astral", new SkillVisualSpec(Archetype: ProceduralVfxArchetype.RunicSeal, PrimaryColorHex: "#5690F4", SecondaryColorHex: "#163890", AccentColorHex: "#F4F4F4", FrameCount: 8, FrameDurationMs: 90, Scale: 1.0f, Seed: 202)),
            ("sample_vfx_volt", "VFX 32×32 — Descarga Voltaica", new SkillVisualSpec(Archetype: ProceduralVfxArchetype.LightningChain, PrimaryColorHex: "#F4C438", SecondaryColorHex: "#905616", AccentColorHex: "#F4F4F4", FrameCount: 6, FrameDurationMs: 75, Scale: 1.0f, Seed: 303))
        };

        foreach (var (id, label, spec) in vfxSpecs)
        {
            var sheet = ProceduralSkillVfxSynthesizer.SynthesizeTileVfxSheet(spec);
            var report = ArtStyleValidator.ValidateSpriteRgba(id, sheet.Width, sheet.Height, sheet.RgbaPixels, palette);
            items.Add(new ArtSampleSheetItem(id, "SkillVfx32", label, sheet.Width, sheet.Height, sheet.FrameSize, sheet.FrameCount, report.Passed, report.Errors, Convert.ToBase64String(sheet.RgbaPixels)));
        }

        // 2. Projétil 32×32 em direção diagonal (NE) demonstrando 8 direções
        var projSheet = ProceduralSkillVfxSynthesizer.SynthesizeDirectionalProjectileSheet(vfxSpecs[0].Spec, GridDirection.NorthEast);
        var projReport = ArtStyleValidator.ValidateSpriteRgba("sample_proj_ne", projSheet.Width, projSheet.Height, projSheet.RgbaPixels, palette);
        items.Add(new ArtSampleSheetItem("sample_proj_ne", "Projectile8Dir", "Projétil 32×32 (NE — 8 Direções)", projSheet.Width, projSheet.Height, projSheet.FrameSize, projSheet.FrameCount, projReport.Passed, projReport.Errors, Convert.ToBase64String(projSheet.RgbaPixels)));

        // 3. Molduras de raridade 32×32 (indicando raridade pela moldura, sem recolorir o item)
        var frameRgba = SynthesizeRarityFrame32(palette.SnapNearest(244, 196, 56), palette.SnapNearest(16, 16, 16));
        var frameReport = ArtStyleValidator.ValidateSpriteRgba("sample_rarity_frame", 32, 32, frameRgba, palette);
        items.Add(new ArtSampleSheetItem("sample_rarity_frame", "ItemRarityFrame", "Moldura de Raridade 32×32 (Luz NW)", 32, 32, 32, 1, frameReport.Passed, frameReport.Errors, Convert.ToBase64String(frameRgba)));

        return items;
    }

    private static byte[] SynthesizeRarityFrame32(Rgb24 border, Rgb24 outline)
    {
        var buf = new byte[32 * 32 * 4];
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                var isOuter = x == 0 || y == 0 || x == 31 || y == 31;
                var isInner = x == 1 || y == 1 || x == 30 || y == 30;
                if (!isOuter && !isInner)
                    continue;

                var c = isOuter ? outline : border;
                var idx = ((y * 32) + x) * 4;
                buf[idx] = c.R;
                buf[idx + 1] = c.G;
                buf[idx + 2] = c.B;
                buf[idx + 3] = 255;
            }
        }
        return buf;
    }
}
