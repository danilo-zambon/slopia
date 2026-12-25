using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApprovalStudio.Web;
using ApprovalStudio.Web.Models;
using ApprovalStudio.Web.Security;
using Slopia.Contracts;
using Xunit;
using ClientVfx = Slopia.Client.Vfx.ProceduralSkillVfxSynthesizer;
using SharedVfx = Slopia.Simulation.Vfx.ProceduralSkillVfxSynthesizer;

namespace Slopia.Tests;

public sealed class StudioWebPhase1FoundationTests
{
    [Fact]
    public void Shared_Vfx_Synthesizer_Matches_Client_Renderer_Bit_For_Bit()
    {
        var spec = new SkillVisualSpec(
            Archetype: ProceduralVfxArchetype.SlashArc,
            PrimaryColorHex: "#FF5577",
            SecondaryColorHex: "#551133",
            AccentColorHex: "#FFFFFF",
            FrameCount: 6,
            FrameDurationMs: 65,
            Scale: 1.2f,
            Seed: 4242,
            ProjectileArchetype: ProceduralVfxArchetype.PiercingLance,
            ImpactArchetype: ProceduralVfxArchetype.EnergyBeam,
            AreaArchetype: ProceduralVfxArchetype.DomainBarrier,
            OutlineColorHex: "#14101C");

        var clientSheet = ClientVfx.SynthesizeSheet(spec, 64);
        var sharedSheet = SharedVfx.SynthesizeSheet(spec, 64);

        Assert.Equal(clientSheet.Width, sharedSheet.Width);
        Assert.Equal(clientSheet.Height, sharedSheet.Height);
        Assert.Equal(clientSheet.FrameCount, sharedSheet.FrameCount);
        Assert.Equal(clientSheet.RgbaPixels, sharedSheet.RgbaPixels);
    }

    [Fact]
    public async Task Studio_Web_Enforces_Private_Login_Csrf_And_Imports_Skills_And_Private_Refs()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"slopia_studio_p1_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var repoRoot = FindRepoRoot();
            var privRefsDir = Path.Combine(repoRoot, "tools", "ApprovalStudio", "private-references");
            if (!File.Exists(Path.Combine(privRefsDir, "mandatory_55_stress_test_dossiers.json")))
            {
                privRefsDir = Path.Combine(tempRoot, "synthetic-private-refs");
                Directory.CreateDirectory(privRefsDir);
                var payload = Slopia.Content.ContentBundleCompiler.ReadDirectoryPayload(Path.Combine(repoRoot, "data"));
                var synthetic = payload.Skills.Take(55).Select((s, idx) => new
                {
                    publicSkillId = s.Id,
                    workCode = idx % 2 == 0 ? "jjk" : "hxh",
                    characterRole = idx % 2 == 0 ? "Principal" : "Secundario",
                    originalReference = $"SynthChar{idx} — SynthTech{idx}"
                });
                File.WriteAllText(
                    Path.Combine(privRefsDir, "mandatory_55_stress_test_dossiers.json"),
                    JsonSerializer.Serialize(synthetic));
            }

            var options = new StudioWebOptions(
                DataDirectory: Path.Combine(repoRoot, "data"),
                PrivateReferencesDirectory: privRefsDir,
                PrivateStateDirectory: Path.Combine(tempRoot, "state"),
                BundleOutputPath: Path.Combine(tempRoot, "world_v1.pak"),
                ReleasesDirectory: Path.Combine(tempRoot, "releases"),
                AdminUsername: "curator_test",
                AdminPassword: "StrongPassword!123");

            await using var app = ApprovalStudio.Web.Program.BuildStudioApp(options, ["http://127.0.0.1:0"]);
            await app.StartAsync();

            var baseAddress = new Uri(app.Urls.First());
            var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), UseCookies = true };
            using var client = new HttpClient(handler) { BaseAddress = baseAddress };

            // 1. Sem login deve retornar 401
            var unauthResp = await client.GetAsync("/api/skills/summary");
            Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

            // 2. Senha incorreta deve retornar 401
            var badLogin = await client.PostAsJsonAsync("/api/auth/login", new { username = "curator_test", password = "wrong" });
            Assert.Equal(HttpStatusCode.Unauthorized, badLogin.StatusCode);

            // 3. Login válido deve setar cookie HttpOnly e retornar CSRF token
            var goodLogin = await client.PostAsJsonAsync("/api/auth/login", new { username = "curator_test", password = "StrongPassword!123" });
            Assert.Equal(HttpStatusCode.OK, goodLogin.StatusCode);
            var loginJson = await goodLogin.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(loginJson.GetProperty("authenticated").GetBoolean());
            var csrf = loginJson.GetProperty("csrfToken").GetString();
            Assert.False(string.IsNullOrWhiteSpace(csrf));

            // 4. Catálogo inicial deve conter todas as 105 skills e as 55 referências privadas importadas
            var summaryResp = await client.GetAsync("/api/skills/summary");
            Assert.Equal(HttpStatusCode.OK, summaryResp.StatusCode);
            var summaryJson = await summaryResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(summaryJson.GetProperty("totalSkills").GetInt32() >= 105);
            Assert.True(summaryJson.GetProperty("totalPrivateReferences").GetInt32() >= 55);

            // 5. POST sem header CSRF deve retornar 403
            var spec = new SkillVisualSpec(
                Archetype: ProceduralVfxArchetype.RunicSeal,
                PrimaryColorHex: "#66CCFF",
                SecondaryColorHex: "#224488",
                AccentColorHex: "#FFFFFF",
                FrameCount: 6,
                FrameDurationMs: 70,
                Scale: 1.0f,
                Seed: 1337);
            var noCsrf = await client.PostAsJsonAsync("/api/vfx/render", new { visual = spec, phase = "Combined", frameSize = 64 });
            Assert.Equal(HttpStatusCode.Forbidden, noCsrf.StatusCode);

            // 6. POST com CSRF válido renderiza exatamente os mesmos pixels do jogo
            using var vfxReq = new HttpRequestMessage(HttpMethod.Post, "/api/vfx/render")
            {
                Content = JsonContent.Create(new { visual = spec, phase = "Combined", frameSize = 64 })
            };
            vfxReq.Headers.Add(StudioAuthService.CsrfHeaderName, csrf);
            var vfxResp = await client.SendAsync(vfxReq);
            Assert.Equal(HttpStatusCode.OK, vfxResp.StatusCode);
            var vfxJson = await vfxResp.Content.ReadFromJsonAsync<JsonElement>();
            var renderedBytes = Convert.FromBase64String(vfxJson.GetProperty("rgbaBase64").GetString()!);
            var expectedClient = ClientVfx.SynthesizeSheet(spec, 64);
            Assert.Equal(expectedClient.RgbaPixels, renderedBytes);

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
