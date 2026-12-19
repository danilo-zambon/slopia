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

    [Fact]
    public void OtspSpritePack_PixelArtFullTibiaPack_DecodesGroundsTreesItemsAnd4DirectionalWalkingOutfitsWhenPresent()
    {
        // Se a pasta local pixelart/ (gitignored) não estiver presente (ex.: GitHub Actions CI), valida apenas que Preferred resolve para Default!
        var preferred = OtspSpritePack.Preferred;
        Assert.NotNull(preferred);

        var fullPack = OtspSpritePack.PixelArtPack;
        if (fullPack is null)
            return;

        Assert.True(fullPack.IsFullTibiaClientPack);
        Assert.True(fullPack.ItemCount >= 11000);
        Assert.True(fullPack.OutfitCount >= 360);

        // Valida terrenos, árvores, mobília, portais e equipamentos reais de Tibia.dat / Tibia.spr
        int[] verifiedItems = [106, 231, 351, 104, 356, 410, 622, 629, 727, 799, 1949, 1998, 2472, 3614, 3615, 3687, 3271, 3414, 3366, 3079, 266, 268];
        foreach (var id in verifiedItems)
        {
            Assert.True(fullPack.TryComposeItem(id, out var w, out var h, out var rgba), $"Item Tibia #{id} deveria decodificar.");
            Assert.True(OtspSpritePack.ComputeOpaqueBounds(rgba, w, h).W > 0, $"Item Tibia #{id} deveria possuir pixels opacos.");
        }

        // Valida caminhada 4-direcional (fases 0..3 distintas!) em Heróis (Knight #131, Mage #130) e Monstros (Lobo #27, Aranha #38, Dragão #34, Hidra #121, Carniphila #120)
        int[] verifiedOutfits = [131, 130, 129, 152, 27, 52, 38, 19, 34, 35, 121, 120, 67, 110];
        foreach (var oid in verifiedOutfits)
        {
            for (var dir = 0; dir < 4; dir++)
            {
                Assert.True(fullPack.TryComposeOutfit(oid, dir, phase: 0, out var w0, out var h0, out var f0), $"Outfit Tibia #{oid} dir={dir} parado falhou.");
                Assert.True(fullPack.TryComposeOutfit(oid, dir, phase: 1, out var w1, out var h1, out var f1), $"Outfit Tibia #{oid} dir={dir} passo 1 falhou.");
                Assert.Equal(w0, w1);
                Assert.Equal(h0, h1);
                Assert.True(OtspSpritePack.ComputeOpaqueBounds(f0, w0, h0).W > 8);
                Assert.True(OtspSpritePack.ComputeOpaqueBounds(f1, w1, h1).W > 8);
                Assert.False(f0.AsSpan().SequenceEqual(f1), $"Outfit Tibia #{oid} dir={dir} deve animar entre parado (phase=0) e andando (phase=1)!");
            }
        }
    }
}
