using Slopia.Core.Sprites;
using Xunit;

namespace Slopia.Tests;

public sealed class OtspSpritePackTests
{
    [Fact]
    public void OtspSpritePack_DefaultLoadsSuccessfullyWithExpectedCounts()
    {
        var pack = OtspSpritePack.Default;
        Assert.NotNull(pack);
        Assert.Equal(2712, pack!.ItemCount);
        Assert.Equal(46, pack.OutfitCount);
        Assert.Equal(64, pack.EffectCount);
        Assert.Equal(60, pack.MissileCount);
        Assert.Equal(7691u, pack.SpriteCount);
    }

    [Fact]
    public void OtspSpritePack_DecodesGroundsBordersPropsItemsAndEffectsWithRealPixels()
    {
        var pack = OtspSpritePack.Default!;
        Assert.NotNull(pack);

        // Terrenos, Bordas 12-peças, Árvores/Props e Equipamentos
        int[] sampleItems =
        [
            106, 126, 145, 159, 171, 2260, // Grounds
            227, 238, 315, 326, 399, 410,  // 12-piece borders
            1506, 1530, 1586, 1111, 1151,  // Trees & Town props
            1686, 1927, 2129, 2130         // Weapons, Shields, Potions
        ];

        foreach (var id in sampleItems)
        {
            Assert.True(pack.TryComposeItem(id, out var w, out var h, out var rgba), $"Item OTSP #{id} deveria decodificar com sucesso.");
            Assert.True(w >= 32 && h >= 32);
            var (_, _, bw, bh) = OtspSpritePack.ComputeOpaqueBounds(rgba, w, h);
            Assert.True(bw > 0 && bh > 0, $"Item OTSP #{id} deveria ter pixels opacos.");
        }

        // Efeitos Mágicos 1..15
        for (var eid = 1; eid <= 15; eid++)
        {
            Assert.True(pack.TryComposeEffect(eid, phase: 0, out var w, out var h, out var rgba), $"Effect OTSP #{eid} deveria decodificar.");
            var (_, _, bw, bh) = OtspSpritePack.ComputeOpaqueBounds(rgba, w, h);
            Assert.True(bw > 0 && bh > 0, $"Effect OTSP #{eid} deveria ter pixels opacos.");
        }
    }

    [Fact]
    public void OtspSpritePack_ColorMaskedOutfitRecolorsDistinctlyAcrossAll4Directions()
    {
        var pack = OtspSpritePack.Default!;
        Assert.NotNull(pack);

        for (var dir = 0; dir < 4; dir++)
        {
            Assert.True(pack.TryComposeOutfit(
                outfitId: 45,
                tibiaDirection: dir,
                phase: 0,
                out var w1,
                out var h1,
                out var rgbaCrimson,
                addonMask: 3,
                headColor: (240, 210, 90),
                primaryColor: (210, 36, 48),
                secondaryColor: (46, 52, 72),
                detailColor: (248, 208, 72)));

            Assert.True(pack.TryComposeOutfit(
                outfitId: 45,
                tibiaDirection: dir,
                phase: 0,
                out var w2,
                out var h2,
                out var rgbaAzure,
                addonMask: 3,
                headColor: (38, 34, 46),
                primaryColor: (38, 128, 224),
                secondaryColor: (28, 68, 112),
                detailColor: (196, 134, 255)));

            Assert.Equal(w1, w2);
            Assert.Equal(h1, h2);
            Assert.False(rgbaCrimson.AsSpan().SequenceEqual(rgbaAzure), $"Outfit #45 direção {dir} deveria mudar pixels conforme a paleta do jogador.");
        }

        // Bosses 2x2 reais (Dragão #25 e Demônio #46)
        Assert.True(pack.TryComposeOutfit(25, tibiaDirection: 2, phase: 0, out var dw, out var dh, out var drgba));
        Assert.Equal(64, dw);
        Assert.Equal(64, dh);
        Assert.True(OtspSpritePack.ComputeOpaqueBounds(drgba, dw, dh).W > 16);

        Assert.True(pack.TryComposeOutfit(46, tibiaDirection: 2, phase: 0, out var bw, out var bh, out var brgba));
        Assert.Equal(64, bw);
        Assert.Equal(64, bh);
        Assert.True(OtspSpritePack.ComputeOpaqueBounds(brgba, bw, bh).W > 16);
    }
}
