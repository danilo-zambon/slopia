using System.Text.Json;
using Slopia.Client.Graphics;
using Xunit;

namespace Slopia.Tests;

public sealed class HdPixelArtManifestTests
{
    private static string ResolveRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Slopia.sln")))
                return dir.FullName;
        }
        throw new InvalidOperationException("Não foi possível localizar Slopia.sln.");
    }

    [Fact]
    public void HdArtManifest_AllDeclaredAssetsExistAndHaveValidDrawScales()
    {
        var root = ResolveRepoRoot();
        var manifestPath = Path.Combine(root, "data", "sprites", "hd_art_manifest.json");
        Assert.True(File.Exists(manifestPath), "data/sprites/hd_art_manifest.json deve existir.");

        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var doc = JsonSerializer.Deserialize<HdArtManifestDocument>(File.ReadAllText(manifestPath), opts);
        Assert.NotNull(doc);
        Assert.NotNull(doc!.Creatures);
        Assert.True(doc.Creatures!.Count >= 14, "Manifesto deve conter ao menos as 14 invocações/boneco base.");

        var seenOutfits = new HashSet<ushort>();
        foreach (var c in doc.Creatures)
        {
            Assert.True(c.OutfitId >= 9001 && c.OutfitId <= 9999, $"OutfitId HD inválido: {c.OutfitId}");
            Assert.True(seenOutfits.Add(c.OutfitId), $"OutfitId HD duplicado no manifesto: {c.OutfitId}");
            Assert.InRange(c.DrawScaleSqm, 0.5f, 4.0f);

            var baseFull = Path.Combine(root, c.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(baseFull), $"Sprite base HD ausente: {c.RelativePath}");

            if (!string.IsNullOrWhiteSpace(c.WalkRelativePath))
            {
                var walkFull = Path.Combine(root, c.WalkRelativePath.Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(walkFull), $"Strip walk HD ausente: {c.WalkRelativePath}");
            }
        }

        foreach (var it in doc.Items ?? [])
        {
            Assert.True(it.SpriteItemId > 0);
            var full = Path.Combine(root, it.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"Sprite HD de item ausente: {it.RelativePath}");
        }

        foreach (var p in doc.Props ?? [])
        {
            var full = Path.Combine(root, p.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"Sprite HD de prop ausente: {p.RelativePath}");
        }

        foreach (var t in doc.Terrains ?? [])
        {
            var full = Path.Combine(root, t.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"Sprite HD de terreno ausente: {t.RelativePath}");
        }

        foreach (var w in doc.Walls ?? [])
        {
            var full = Path.Combine(root, w.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"Sprite HD de parede ausente: {w.RelativePath}");
        }
    }
}
