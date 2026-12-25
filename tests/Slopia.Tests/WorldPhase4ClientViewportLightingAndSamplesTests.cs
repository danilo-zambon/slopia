using ApprovalStudio.Web.Services;
using Slopia.Client.Graphics;
using Slopia.Contracts;
using Xunit;

namespace Slopia.Tests;

public sealed class WorldPhase4ClientViewportLightingAndSamplesTests
{
    [Fact]
    public void Client_Render_Rules_Enforce_15x11_Integer_Zoom_Cave_Darkness_DayNight_And_3Stage_Corpse()
    {
        Assert.Equal(15, TibiaClassicRenderRules.ViewportColumns);
        Assert.Equal(11, TibiaClassicRenderRules.ViewportRows);
        Assert.Equal(32, TibiaClassicRenderRules.ComputeScaledTilePixels(1));
        Assert.Equal(64, TibiaClassicRenderRules.ComputeScaledTilePixels(2));

        // Dia vs Noite na superfície, e Caverna (Z < 0) escura iluminada por tocha
        Assert.Equal(1.0f, TibiaClassicRenderRules.ComputeAmbientLight(0, 12.0));
        Assert.True(TibiaClassicRenderRules.ComputeAmbientLight(0, 2.0) < 0.5f);
        Assert.True(TibiaClassicRenderRules.ComputeAmbientLight(-1, 12.0) < 0.2f);

        var darkTile = new TileCoord(10, 10, -1);
        var litTile = new TileCoord(11, 10, -1);
        var torch = new List<(TileCoord, int)> { (new TileCoord(11, 10, -1), 4) };
        Assert.True(TibiaClassicRenderRules.ComputeTileLightLevel(litTile, 12.0, torch) > 0.9f);
        Assert.True(TibiaClassicRenderRules.ComputeTileLightLevel(darkTile, 12.0, []) < 0.2f);

        // Cobertura de andares superiores
        Assert.True(TibiaClassicRenderRules.ShouldRenderUpperFloor(1, 0, playerIsUnderRoof: false));
        Assert.False(TibiaClassicRenderRules.ShouldRenderUpperFloor(1, 0, playerIsUnderRoof: true));
        Assert.False(TibiaClassicRenderRules.ShouldRenderUpperFloor(0, -1, playerIsUnderRoof: false));

        // 3 estágios de decomposição de corpos
        Assert.Equal(CorpseDecayStage.Fresh, TibiaClassicRenderRules.ComputeCorpseDecayStage(10, 100));
        Assert.Equal(CorpseDecayStage.Decaying, TibiaClassicRenderRules.ComputeCorpseDecayStage(50, 100));
        Assert.Equal(CorpseDecayStage.SkeletalRemains, TibiaClassicRenderRules.ComputeCorpseDecayStage(90, 100));
    }

    [Fact]
    public void Generated_Art_Review_Samples_All_Pass_216_Palette_And_Zero_AntiAlias_Validation()
    {
        var samples = ArtSampleSheetGenerator.GenerateReviewSamples();
        Assert.True(samples.Count >= 5);
        foreach (var s in samples)
            Assert.True(s.PassedPaletteAndStyleValidation, $"{s.Id}: {string.Join("; ", s.ValidationErrors)}");
    }
}
