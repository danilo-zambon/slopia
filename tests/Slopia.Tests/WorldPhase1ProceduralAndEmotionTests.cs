using Slopia.Content;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

public sealed class WorldPhase1ProceduralAndEmotionTests
{
    [Fact]
    public void Procedural_World_Persists_Seed_Covers_All_5_Emotions_And_Validates_100_Percent_Reachability()
    {
        var repoRoot = FindRepoRoot();
        var content = ContentBundleCompiler.LoadFromDirectory(Path.Combine(repoRoot, "data"));
        var tempSeedFile = Path.Combine(Path.GetTempPath(), $"slopia_seed_{Guid.NewGuid():N}.json");

        try
        {
            var seed1 = ProceduralWorldGenerator.LoadOrCreatePersistedSeed(tempSeedFile, 0xCAFEBABEUL);
            var seed2 = ProceduralWorldGenerator.LoadOrCreatePersistedSeed(tempSeedFile, 0x12345678UL);
            Assert.Equal(seed1, seed2);
            Assert.Equal(0xCAFEBABEUL, seed1);

            var gridA = new WorldGrid3D();
            var mapA = ProceduralWorldGenerator.GenerateWorld(gridA, content, seed1);

            var gridB = new WorldGrid3D();
            var mapB = ProceduralWorldGenerator.GenerateWorld(gridB, content, seed1);

            // Determinismo pela mesma semente
            Assert.Equal(mapA.Cities.Count, mapB.Cities.Count);
            Assert.Equal(mapA.Cities.Select(c => c.TempleCenter), mapB.Cities.Select(c => c.TempleCenter));
            Assert.Equal(mapA.Hunts.Select(h => h.Center), mapB.Hunts.Select(h => h.Center));

            // Todas as 5 emoções dominantes presentes em dados e no mundo
            Assert.Equal(5, content.RegionEmotions.Count);
            Assert.Contains(RegionEmotionKind.Fear, mapA.SectorEmotions.Values);
            Assert.Contains(RegionEmotionKind.Resentment, mapA.SectorEmotions.Values);
            Assert.Contains(RegionEmotionKind.Regret, mapA.SectorEmotions.Values);
            Assert.Contains(RegionEmotionKind.Despair, mapA.SectorEmotions.Values);
            Assert.Contains(RegionEmotionKind.Desire, mapA.SectorEmotions.Values);

            // Cidades com templo PZ, depósito e NPCs
            Assert.True(mapA.Cities.Count >= 3);
            foreach (var city in mapA.Cities)
            {
                Assert.True(gridA.IsProtectionZone(city.TempleCenter));
                Assert.True(city.Npcs.Count >= 4);
            }

            // Validação automática BFS 3D: 100% dos pontos alcançáveis (incluindo bosses de dungeons em Z=-3!)
            Assert.True(mapA.Reachability.AllReachable, string.Join("; ", mapA.Reachability.UnreachablePoints));
            Assert.True(mapA.Reachability.CheckedPointsOfInterest >= 20);
        }
        finally
        {
            try { File.Delete(tempSeedFile); } catch { }
        }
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
