using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApprovalStudio.Web;
using ApprovalStudio.Web.Models;
using ApprovalStudio.Web.Security;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Xunit;

namespace Slopia.Tests;

public sealed class StudioWebPhase5And6ArenaAndPublishTests
{
    [Fact]
    public async Task Arena_Runs_Real_20Hz_Simulation_Against_Dummy_And_Boss_3x3()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"slopia_studio_p5_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var repoRoot = FindRepoRoot();
            var options = CreateOptions(repoRoot, tempRoot);
            await using var app = ApprovalStudio.Web.Program.BuildStudioApp(options, ["http://127.0.0.1:0"]);
            await app.StartAsync();

            var (client, csrf) = await LoginClientAsync(app);

            // 1. Teste contra Boneco Estático
            var dummyResp = await PostCsrfAsync(client, csrf, "/api/arena/run", new
            {
                skillId = "crimson_wave_slash",
                scenario = "dummy",
                facing = "North",
                targetOffsetX = 0,
                targetOffsetY = -1,
                durationTicks = 40
            });
            Assert.Equal(HttpStatusCode.OK, dummyResp.StatusCode);
            var dummyJson = await dummyResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(dummyJson.GetProperty("affectedTiles").GetArrayLength() >= 1);
            Assert.Equal(2, dummyJson.GetProperty("entities").GetArrayLength());

            // 2. Teste contra Boss de Treino 3×3
            var bossResp = await PostCsrfAsync(client, csrf, "/api/arena/run", new
            {
                skillId = "crimson_wave_slash",
                scenario = "boss_3x3",
                facing = "North",
                targetOffsetX = 0,
                targetOffsetY = -1,
                durationTicks = 50
            });
            Assert.Equal(HttpStatusCode.OK, bossResp.StatusCode);
            var bossJson = await bossResp.Content.ReadFromJsonAsync<JsonElement>();
            var bossEntity = bossJson.GetProperty("entities").EnumerateArray().First(e => e.GetProperty("isBoss").GetBoolean());
            Assert.Equal(3, bossEntity.GetProperty("footprintW").GetInt32());
            Assert.Equal(3, bossEntity.GetProperty("footprintH").GetInt32());

            await app.StopAsync();
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task Atomic_Publish_Enforces_Tree_Integrity_Triggers_Live_HotReload_And_Supports_Rollback()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"slopia_studio_p6_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var repoRoot = FindRepoRoot();
            var options = CreateOptions(repoRoot, tempRoot);
            await using var app = ApprovalStudio.Web.Program.BuildStudioApp(options, ["http://127.0.0.1:0"]);
            await app.StartAsync();

            var (client, csrf) = await LoginClientAsync(app);

            // 1. Marca um nó da árvore breath_cadence como Deferred -> publicação da árvore DEVE ser bloqueada!
            var deferNode = await PostCsrfAsync(client, csrf, "/api/nodes/breath_r1/review", new { decision = "Deferred" });
            Assert.Equal(HttpStatusCode.OK, deferNode.StatusCode);

            var blockedPub = await PostCsrfAsync(client, csrf, "/api/publish", new { summary = "Deve falhar por árvore incompleta" });
            Assert.Equal(HttpStatusCode.BadRequest, blockedPub.StatusCode);

            // 2. Aprova o nó pendente -> árvore volta a ficar 100% íntegra e publicação v1 sucede!
            var approveNode = await PostCsrfAsync(client, csrf, "/api/nodes/breath_r1/review", new { decision = "Approved" });
            Assert.Equal(HttpStatusCode.OK, approveNode.StatusCode);

            var pubV1 = await PostCsrfAsync(client, csrf, "/api/publish", new { summary = "Release oficial v1" });
            Assert.Equal(HttpStatusCode.OK, pubV1.StatusCode);
            var v1Json = await pubV1.Content.ReadFromJsonAsync<JsonElement>();
            var v1Hash = v1Json.GetProperty("release").GetProperty("contentHash").GetString()!;
            Assert.True(File.Exists(options.BundleOutputPath));

            // 3. Carrega no HotReloadContentStore + AuthoritativeWorldLoop real (simulando servidor rodando!)
            var initialContent = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(options.BundleOutputPath));
            var contentStore = new HotReloadContentStore(initialContent);
            using var watcher = new LiveBundleReloadWatcher(contentStore, Path.GetDirectoryName(options.BundleOutputPath)!, enableFileSystemWatcher: false);
            var worldLoop = new AuthoritativeWorldLoop(contentStore);
            Assert.Equal(v1Hash, worldLoop.CurrentContent.ContentHash);

            // 4. Edita skill publicada -> gera v2 pendente -> aprova v2 -> publica v2 atomicamente!
            var detail = await client.GetFromJsonAsync<JsonElement>("/api/skills/crimson_wave_slash");
            var sk = JsonSerializer.Deserialize<SpatialSkillDefinition>(detail.GetProperty("skill").GetRawText(), ContentBundleCompiler.JsonOptions)!;
            var gl = JsonSerializer.Deserialize<Dictionary<string, string>>(detail.GetProperty("glossaryEntries").GetRawText(), ContentBundleCompiler.JsonOptions)!;
            var edited = sk with { CooldownMs = sk.CooldownMs + 250 };

            var putReq = new HttpRequestMessage(HttpMethod.Put, "/api/skills/crimson_wave_slash")
            {
                Content = JsonContent.Create(new { skill = edited, glossaryEntries = gl })
            };
            putReq.Headers.Add(StudioAuthService.CsrfHeaderName, csrf);
            var putResp = await client.SendAsync(putReq);
            Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);
            var v2VersionId = (await putResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("versionId").GetInt64();

            var appV2 = await PostCsrfAsync(client, csrf, $"/api/skills/crimson_wave_slash/versions/{v2VersionId}/review", new { decision = "Approved" });
            Assert.Equal(HttpStatusCode.OK, appV2.StatusCode);

            var pubV2 = await PostCsrfAsync(client, csrf, "/api/publish", new { summary = "Release v2 com ajuste de cooldown" });
            Assert.Equal(HttpStatusCode.OK, pubV2.StatusCode);
            var v2Hash = (await pubV2.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("release").GetProperty("contentHash").GetString()!;
            Assert.NotEqual(v1Hash, v2Hash);

            // LiveBundleReloadWatcher detecta novo .pak e AuthoritativeWorldLoop comita sem reinício!
            Assert.True(watcher.TryStagePakFile(options.BundleOutputPath, out _, out _));
            worldLoop.StepSingleTick();
            Assert.Equal(v2Hash, worldLoop.CurrentContent.ContentHash);
            Assert.Equal(edited.CooldownMs, worldLoop.CurrentContent.Skills["crimson_wave_slash"].CooldownMs);

            // 5. Reversão atômica para Release v1 restaura hash e cooldown originais sem reinício!
            var rbResp = await PostCsrfAsync(client, csrf, "/api/publish/rollback/1", new { });
            Assert.Equal(HttpStatusCode.OK, rbResp.StatusCode);
            Assert.True(watcher.TryStagePakFile(options.BundleOutputPath, out _, out _));
            worldLoop.StepSingleTick();
            Assert.Equal(v1Hash, worldLoop.CurrentContent.ContentHash);
            Assert.Equal(sk.CooldownMs, worldLoop.CurrentContent.Skills["crimson_wave_slash"].CooldownMs);

            await app.StopAsync();
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static StudioWebOptions CreateOptions(string repoRoot, string tempRoot) => new(
        DataDirectory: Path.Combine(repoRoot, "data"),
        PrivateReferencesDirectory: Path.Combine(repoRoot, "tools", "ApprovalStudio", "private-references"),
        PrivateStateDirectory: Path.Combine(tempRoot, "state"),
        BundleOutputPath: Path.Combine(tempRoot, "bundles", "world_v1.pak"),
        ReleasesDirectory: Path.Combine(tempRoot, "releases"),
        AdminUsername: "curator_p56",
        AdminPassword: "StrongPassword!123");

    private static async Task<(HttpClient Client, string Csrf)> LoginClientAsync(Microsoft.AspNetCore.Builder.WebApplication app)
    {
        var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), UseCookies = true };
        var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.First()) };
        var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "curator_p56", password = "StrongPassword!123" });
        var csrf = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("csrfToken").GetString()!;
        return (client, csrf);
    }

    private static Task<HttpResponseMessage> PostCsrfAsync(HttpClient client, string csrf, string url, object body)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        req.Headers.Add(StudioAuthService.CsrfHeaderName, csrf);
        return client.SendAsync(req);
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
