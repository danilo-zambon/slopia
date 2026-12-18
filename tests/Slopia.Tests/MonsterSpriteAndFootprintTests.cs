using Slopia.Core.Models;
using Slopia.Core.Sprites;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class MonsterSpriteAndFootprintTests
{
    [Fact]
    public void AllBestiarySpecies_PassSemanticSpriteCoherenceValidation()
    {
        var allSpecies = WorldSimulation.GetAllBestiarySpeciesForValidation();
        Assert.NotEmpty(allSpecies);

        var issues = MonsterSpriteValidator.ValidateSpecies(allSpecies);
        Assert.True(
            issues.Count == 0,
            "Incoerências de sprite detectadas no bestiário:\n" +
            string.Join("\n", issues.Select(i => $"- {i.MonsterName} => {i.Archetype}: {i.Reason}")));
    }

    [Fact]
    public void OtspOutfitValidator_RejectsMismatchedCreatures_SuchAsCatForWolfOrCaterpillarForSlime()
    {
        // Regressões reais que foram corrigidas:
        Assert.False(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Wolf, 1));        // #1 é Gato Preto, jamais Lobo!
        Assert.False(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.WolfFrost, 1));   // #1 é Gato Preto!
        Assert.False(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Kitsune, 1));     // #1 é Gato Preto!
        Assert.False(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.SlimeGreen, 29)); // #29 é Lagarta!
        Assert.False(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Spider, 8));      // #8 é Besouro!
        Assert.False(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Serpent, 13));    // #13 é Centopeia!
        Assert.False(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Plant, 14));      // #14 é Vespa!
        Assert.False(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Bat, 9));         // #9 é Gaivota/Ave!

        // Correspondências reais verificadas em otsp.dat devem passar:
        Assert.True(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Goblin, 7));
        Assert.True(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Lion, 11));
        Assert.True(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Yeti, 12));
        Assert.True(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Dragon, 25));
        Assert.True(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Demon, 46));
        Assert.True(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Skeleton, 3));
        Assert.True(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Knight, 23));
        Assert.True(MonsterSpriteValidator.IsOtspOutfitCoherentForArchetype(EnemySpriteArchetype.Vampire, 36));
    }

    [Fact]
    public void RectangularMonsterFootprints_AreClampedTo3x3AndNon1x1AreRarerButPresent()
    {
        // Geometria retangular exata
        Assert.Equal((9, 10, 10, 10), WorldMonsterFootprint.GetBounds(10, 10, 2, 1));
        Assert.Equal((10, 9, 10, 10), WorldMonsterFootprint.GetBounds(10, 10, 1, 2));
        Assert.Equal((9, 9, 11, 10), WorldMonsterFootprint.GetBounds(10, 10, 3, 2));
        Assert.Equal((9, 9, 10, 11), WorldMonsterFootprint.GetBounds(10, 10, 2, 3));
        Assert.Equal((9, 9, 11, 11), WorldMonsterFootprint.GetBounds(10, 10, 3, 3));
        Assert.True(WorldMonsterFootprint.ContainsTile(10, 10, 2, 1, 9, 10));
        Assert.False(WorldMonsterFootprint.ContainsTile(10, 10, 2, 1, 10, 9));

        // Distribuição estatística sobre o bestiário: variedade real (1x1, 2x1, 1x2, 2x2, 3x2, 2x3, 3x3), nunca > 3x3,
        // e monstros != 1x1 mais raros que 1x1 (porém frequentes o bastante para serem vistos regularmente!)
        var rng = new Random(2026);
        var species = WorldSimulation.GetAllBestiarySpeciesForValidation();
        var shapes = new HashSet<(int W, int H)>();
        var total = 0;
        var non1x1 = 0;

        for (var i = 0; i < 20; i++)
        {
            foreach (var (name, glyph, _) in species)
            {
                var (w, h) = WorldSimulation.DetermineMonsterFootprint(name, glyph, level: 45, false, false, false, rng);
                Assert.InRange(w, 1, 3);
                Assert.InRange(h, 1, 3);
                shapes.Add((w, h));
                total++;
                if (w > 1 || h > 1) non1x1++;
            }
        }

        var non1x1Ratio = (double)non1x1 / total;
        Assert.Contains((1, 1), shapes);
        Assert.Contains((2, 1), shapes);
        Assert.Contains((1, 2), shapes);
        Assert.Contains((2, 2), shapes);
        Assert.Contains((3, 2), shapes);
        Assert.Contains((2, 3), shapes);
        Assert.Contains((3, 3), shapes);
        Assert.True(non1x1Ratio is >= 0.18 and <= 0.45, $"Proporção de monstros != 1x1 fora da faixa esperada: {non1x1Ratio:P1}");
    }

    [Fact]
    public void CustomPixelArtMonsterPngSheets_All13SpeciesExistWithValidPngHeader()
    {
        var probe = new DirectoryInfo(AppContext.BaseDirectory);
        string? monstersDir = null;
        for (var i = 0; i < 8 && probe is not null; i++)
        {
            var cand = Path.Combine(probe.FullName, "data", "sprites", "monsters");
            if (Directory.Exists(cand))
            {
                monstersDir = cand;
                break;
            }
            probe = probe.Parent;
        }

        Assert.NotNull(monstersDir);
        string[] expectedIds =
        [
            "wolf", "kitsune", "slime", "spider", "serpent", "bat",
            "phoenix", "hydra", "ent", "golem", "mushroom", "plant", "firebeast"
        ];
        byte[] pngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        foreach (var id in expectedIds)
        {
            var path = Path.Combine(monstersDir!, $"{id}.png");
            Assert.True(File.Exists(path), $"Falta sprite PNG real para o monstro: {id}.png");
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length > 1000, $"Arquivo {id}.png muito pequeno/corrompido.");
            Assert.Equal(pngMagic, bytes.Take(8).ToArray());
        }
    }
}
