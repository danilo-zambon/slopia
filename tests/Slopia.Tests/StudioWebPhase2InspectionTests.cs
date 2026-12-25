using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApprovalStudio.Web;
using ApprovalStudio.Web.Models;
using Xunit;

namespace Slopia.Tests;

public sealed class StudioWebPhase2InspectionTests
{
    [Fact]
    public async Task Inspection_Returns_Full_Skill_Sheet_AutoReview_Similar_Combos_And_Filters()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"slopia_studio_p2_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var repoRoot = FindRepoRoot();
            var privRefsDir = Path.Combine(repoRoot, "tools", "ApprovalStudio", "private-references");
            if (!File.Exists(Path.Combine(privRefsDir, "mandatory_55_stress_test_dossiers.json")))
            {
                privRefsDir = Path.Combine(tempRoot, "synthetic-private-refs");
                Directory.CreateDirectory(privRefsDir);
                string[] works =
                [
                    "jjk", "hxh", "bleach", "black_clover", "jjk_modulo", "one_piece", "frieren", "demon_slayer", "naruto",
                    "jojo", "chainsaw_man", "mha", "mashle", "berserk", "akashic_records", "tower_of_god", "tensura", "solo_leveling"
                ];
                var payload = Slopia.Content.ContentBundleCompiler.ReadDirectoryPayload(Path.Combine(repoRoot, "data"));
                var list = new List<object>
                {
                    new { publicSkillId = "reaper_roulette_arsenal", workCode = "hxh", characterRole = "Secundario", originalReference = "Kaito — Roleta Sintetica CI" }
                };
                var idx = 0;
                foreach (var sk in payload.Skills.Where(s => s.Id != "reaper_roulette_arsenal").Take(54))
                {
                    var wc = idx < 3 ? "jjk" : works[idx % works.Length];
                    list.Add(new { publicSkillId = sk.Id, workCode = wc, characterRole = idx % 2 == 0 ? "Principal" : "Secundario", originalReference = $"Ref{idx} — Tecnica CI {idx}" });
                    idx++;
                }
                File.WriteAllText(
                    Path.Combine(privRefsDir, "mandatory_55_stress_test_dossiers.json"),
                    JsonSerializer.Serialize(list));
            }

            var options = new StudioWebOptions(
                DataDirectory: Path.Combine(repoRoot, "data"),
                PrivateReferencesDirectory: privRefsDir,
                PrivateStateDirectory: Path.Combine(tempRoot, "state"),
                BundleOutputPath: Path.Combine(tempRoot, "world_v1.pak"),
                ReleasesDirectory: Path.Combine(tempRoot, "releases"),
                AdminUsername: "curator_p2",
                AdminPassword: "StrongPassword!123");

            await using var app = ApprovalStudio.Web.Program.BuildStudioApp(options, ["http://127.0.0.1:0"]);
            await app.StartAsync();

            var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), UseCookies = true };
            using var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.First()) };

            var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "curator_p2", password = "StrongPassword!123" });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);

            // 1. Metadata de filtros (animes, árvores, individualidades, raridades, mecânicas)
            var meta = await client.GetFromJsonAsync<JsonElement>("/api/catalog/metadata");
            Assert.True(meta.GetProperty("animes").GetArrayLength() >= 18);
            Assert.True(meta.GetProperty("trees").GetArrayLength() >= 8);
            Assert.True(meta.GetProperty("rarities").GetArrayLength() >= 7);

            // 2. Filtro combinado por anime = jjk
            var jjkList = await client.GetFromJsonAsync<JsonElement>("/api/skills?anime=jjk");
            Assert.True(jjkList.GetProperty("total").GetInt32() >= 3);
            foreach (var item in jjkList.GetProperty("items").EnumerateArray())
                Assert.Equal("jjk", item.GetProperty("workCode").GetString());

            // 3. Ficha completa da skill reaper_roulette_arsenal (Kaito — HxH)
            var detail = await client.GetFromJsonAsync<JsonElement>("/api/skills/reaper_roulette_arsenal");
            Assert.Equal("reaper_roulette_arsenal", detail.GetProperty("skillId").GetString());
            Assert.False(string.IsNullOrWhiteSpace(detail.GetProperty("name").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(detail.GetProperty("description").GetString()));
            Assert.True(detail.GetProperty("requiresIndividualApproval").GetBoolean());

            // Referência privada presente apenas no Studio
            var privRef = detail.GetProperty("privateReference");
            Assert.Equal("hxh", privRef.GetProperty("workCode").GetString());
            Assert.Contains("Kaito", privRef.GetProperty("characterName").GetString()!, StringComparison.OrdinalIgnoreCase);

            // Parecer automático (diversão, fidelidade, alertas, simulação)
            var autoReview = detail.GetProperty("autoReview");
            Assert.True(autoReview.GetProperty("passedAllGates").GetBoolean());
            Assert.InRange(autoReview.GetProperty("funScore").GetInt32(), 10, 100);
            Assert.InRange(autoReview.GetProperty("fidelityScore").GetInt32(), 10, 100);
            Assert.True(autoReview.GetProperty("simulation").GetProperty("passed").GetBoolean());

            // Comparação com skills parecidas
            Assert.True(detail.GetProperty("similarSkills").GetArrayLength() >= 1);

            await app.StopAsync();
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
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
