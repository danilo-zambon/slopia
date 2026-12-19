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

    [Fact]
    public void OtspSpritePack_PixelArtFullTibiaPack_VerifiesAllMapGrounds4x4Borders12PieceWallsDoorsTreesAndDecor()
    {
        var fullPack = OtspSpritePack.PixelArtPack;
        if (fullPack is null)
            return;

        // 1. Pisos seamless 4×4 (PatternX/PatternY) e líquidos animados reais do Tibia
        int[] mapGrounds =
        [
            106, 870, 408, 351, 499, 416, 103, 231, 799, 1019, 1020,
            293, 109, 970, 937, 837, 1007, 982, 1152, 622, 629, 728, 412, 1958, 1158
        ];
        foreach (var gid in mapGrounds)
        {
            Assert.True(fullPack.TryComposeItem(gid, out var gw, out var gh, out var grgba), $"Piso Tibia #{gid} falhou.");
            Assert.True(OtspSpritePack.ComputeOpaqueBounds(grgba, gw, gh).W >= 24, $"Piso Tibia #{gid} deveria preencher o tile.");
        }

        // Verifica que a grama #106 possui variações reais na matriz 4×4 (PatternX × PatternY)!
        Assert.True(fullPack.TryComposeItem(106, out _, out _, out var grass00, patternX: 0, patternY: 0));
        Assert.True(fullPack.TryComposeItem(106, out _, out _, out var grass12, patternX: 1, patternY: 2));
        Assert.False(grass00.AsSpan().SequenceEqual(grass12), "Grama #106 deve usar a matriz nativa 4×4 do Tibia com tiles distintos.");

        // 2. Conjuntos completos de 12 bordas reais desenhadas à mão do Tibia (Grama #4531..4542, Pedra #4543..4554, Neve #4503..4514)
        int[] borderBases = [4531, 4543, 4503];
        foreach (var bBase in borderBases)
        {
            for (var off = 0; off < 12; off++)
            {
                var bid = bBase + off;
                Assert.True(fullPack.TryComposeItem(bid, out var bw, out var bh, out var brgba), $"Borda 12-peças Tibia #{bid} falhou.");
                Assert.Equal(32, bw);
                Assert.Equal(32, bh);
                Assert.True(OtspSpritePack.ComputeOpaqueBounds(brgba, bw, bh).W > 0, $"Borda Tibia #{bid} vazia.");
            }
        }

        // 3. Paredes isométricas 45° 64×64, Portas + Arcos, Árvores 64×64, Pontes e Decorações verificadas visualmente
        int[] archAndDecor =
        [
            1450, 1451, 1456, 1452, 1482, 1484, // Stone walls + door archways
            1512, 1513, 1518, 1514,             // Wood walls
            1294, 1295, 1300, 1296,             // Cave walls
            1536, 1539, 4460, 4461, 4462,       // Palisade & Rocky mountains/cliffs
            6853, 6855, 6850, 6852, 5271, 5272, 5273, 5274, // Closed & Open doors
            3614, 3615, 3616, 3618, 3625, 3633, 3639, 3743, // 64×64 Trees (Oak, Pine, Willow, Cherry, Palm, Dead, Giant)
            1178, 1179, 1180, 1188, 1189, 1190,             // Log bridges
            2535, 2025, 2027, 2118, 1998, 1949, 1959, 2018, 2010, // Forge, Statue, Monument, Altar, Fire, Waystone, Portal, Torch
            2983, 2984, 306, 2519, 2481, 2471, 2469, 2472, 2350, 2358, 2374, 2370, 2371, 2463,
            2109, 3718, 1930, 1931, 182, 3677, 3678, 3679, 3680, 3672, 3724, 3726, 3699, 3681,
            3745, 3719, 4573, 4575, 608, 3115, 3641, 3638
        ];
        foreach (var id in archAndDecor)
        {
            Assert.True(fullPack.TryComposeItem(id, out var w, out var h, out var rgba), $"Item arquitetônico/decor Tibia #{id} falhou.");
            Assert.True(OtspSpritePack.ComputeOpaqueBounds(rgba, w, h).W > 0, $"Item Tibia #{id} sem pixels opacos.");
        }
    }
}
