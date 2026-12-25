using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApprovalStudio.Web;
using ApprovalStudio.Web.Models;
using ApprovalStudio.Web.Security;
using Slopia.Content;
using Slopia.Contracts;
using Xunit;

namespace Slopia.Tests;

public sealed class StudioWebPhase3And4WorkflowTests
{
    [Fact]
    public async Task Enforces_OneByOne_Vs_Batch_Approval_Reformulation_Diff_And_Draft_Validation()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"slopia_studio_p34_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var repoRoot = FindRepoRoot();
            var options = new StudioWebOptions(
                DataDirectory: Path.Combine(repoRoot, "data"),
                PrivateReferencesDirectory: Path.Combine(repoRoot, "tools", "ApprovalStudio", "private-references"),
                PrivateStateDirectory: Path.Combine(tempRoot, "state"),
                BundleOutputPath: Path.Combine(tempRoot, "world_v1.pak"),
                ReleasesDirectory: Path.Combine(tempRoot, "releases"),
                AdminUsername: "curator_p3",
                AdminPassword: "StrongPassword!123");

            await using var app = ApprovalStudio.Web.Program.BuildStudioApp(options, ["http://127.0.0.1:0"]);
            await app.StartAsync();

            var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), UseCookies = true };
            using var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.First()) };

            var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "curator_p3", password = "StrongPassword!123" });
            var csrf = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("csrfToken").GetString()!;

            Task<HttpResponseMessage> PostCsrf(string url, object body)
            {
                var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
                req.Headers.Add(StudioAuthService.CsrfHeaderName, csrf);
                return client.SendAsync(req);
            }

            Task<HttpResponseMessage> PutCsrf(string url, object body)
            {
                var req = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body) };
                req.Headers.Add(StudioAuthService.CsrfHeaderName, csrf);
                return client.SendAsync(req);
            }

            // 1. Aprovação em lote de skills ativas deve ser BLOQUEADA (1-a-1 obrigatória)
            var detail = await client.GetFromJsonAsync<JsonElement>("/api/skills/crimson_wave_slash");
            var v1Id = detail.GetProperty("versionId").GetInt64();
            var batchSkillResp = await PostCsrf("/api/skills/batch-approve", new { versionIds = new[] { v1Id } });
            Assert.Equal(HttpStatusCode.BadRequest, batchSkillResp.StatusCode);

            // 2. Nós da constelação: passivos/modificadores simples permitem lote; pontes/keystones bloqueiam lote
            var nodesResp = await client.GetFromJsonAsync<JsonElement>("/api/nodes");
            var nodes = nodesResp.GetProperty("nodes").EnumerateArray().ToList();
            var passiveIds = nodes.Where(n => !n.GetProperty("requiresIndividualApproval").GetBoolean()).Select(n => n.GetProperty("nodeId").GetString()!).ToList();
            var bridgeOrActive = nodes.First(n => n.GetProperty("requiresIndividualApproval").GetBoolean()).GetProperty("nodeId").GetString()!;

            if (passiveIds.Count > 0)
            {
                var okBatchNodes = await PostCsrf("/api/nodes/batch-approve", new { nodeIds = passiveIds });
                Assert.Equal(HttpStatusCode.OK, okBatchNodes.StatusCode);
            }

            var blockedBatchNodes = await PostCsrf("/api/nodes/batch-approve", new { nodeIds = new[] { bridgeOrActive } });
            Assert.Equal(HttpStatusCode.BadRequest, blockedBatchNodes.StatusCode);

            // 3. Editar skill publicada cria v2 pendente de aprovação, preservando v1 publicada
            var originalSkill = JsonSerializer.Deserialize<SpatialSkillDefinition>(
                detail.GetProperty("skill").GetRawText(), ContentBundleCompiler.JsonOptions)!;
            var editedSkill = originalSkill with { CooldownMs = originalSkill.CooldownMs + 500 };
            var glossaryDict = JsonSerializer.Deserialize<Dictionary<string, string>>(
                detail.GetProperty("glossaryEntries").GetRawText(), ContentBundleCompiler.JsonOptions)!;

            var editResp = await PutCsrf("/api/skills/crimson_wave_slash", new { skill = editedSkill, glossaryEntries = glossaryDict, notes = "Ajuste de recarga" });
            Assert.Equal(HttpStatusCode.OK, editResp.StatusCode);
            var v2Json = await editResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, v2Json.GetProperty("versionNumber").GetInt32());
            Assert.Equal("PendingReview", v2Json.GetProperty("status").GetString());
            Assert.False(v2Json.GetProperty("isPublished").GetBoolean());

            var v2Id = v2Json.GetProperty("versionId").GetInt64();

            // 4. Sugestão de melhoria cria v3 com comparação antes/depois (diff)
            var v3Candidate = editedSkill with { ResourceCost = editedSkill.ResourceCost + 5 };
            var suggestResp = await PostCsrf($"/api/skills/crimson_wave_slash/versions/{v2Id}/suggest", new
            {
                suggestion = "Aumentar custo de recurso para equilibrar pressão.",
                revisedSkill = v3Candidate,
                revisedGlossaryEntries = glossaryDict
            });
            Assert.Equal(HttpStatusCode.OK, suggestResp.StatusCode);
            var suggestJson = await suggestResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(3, suggestJson.GetProperty("newVersion").GetProperty("versionNumber").GetInt32());
            Assert.True(suggestJson.GetProperty("diff").GetProperty("changes").GetArrayLength() >= 1);

            // 5. Validação imediata de rascunho detecta vazamento de IP em tempo real
            var badGlossary = new Dictionary<string, string>(glossaryDict)
            {
                [originalSkill.NameKey] = "Getsuga Tenshou de Ichigo"
            };
            var validateResp = await PostCsrf("/api/skills/validate-draft", new { skill = editedSkill, glossaryEntries = badGlossary });
            Assert.Equal(HttpStatusCode.OK, validateResp.StatusCode);
            var valJson = await validateResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.False(valJson.GetProperty("verdict").GetProperty("passedAllGates").GetBoolean());

            // 6. Voltar status para PendingReview (independente de estar Approved ou Rejected) e aprovação em lote selecionada
            var crimsonDetail = await client.GetFromJsonAsync<JsonElement>("/api/skills/crimson_wave_slash");
            var crimsonVid = crimsonDetail.GetProperty("versionId").GetInt64();
            var rejResp = await PostCsrf($"/api/skills/crimson_wave_slash/versions/{crimsonVid}/review", new { decision = "Rejected" });
            Assert.Equal(HttpStatusCode.OK, rejResp.StatusCode);
            var backPendingResp = await PostCsrf($"/api/skills/crimson_wave_slash/versions/{crimsonVid}/review", new { decision = "PendingReview" });
            Assert.Equal(HttpStatusCode.OK, backPendingResp.StatusCode);
            var backPendingJson = await backPendingResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("PendingReview", backPendingJson.GetProperty("status").GetString());

            // Filtro por status=PendingReview retorna a skill recém-revertida
            var pendingList = await client.GetFromJsonAsync<JsonElement>("/api/skills?status=PendingReview");
            Assert.Contains(pendingList.GetProperty("items").EnumerateArray(), it => it.GetProperty("skillId").GetString() == "crimson_wave_slash");

            // Ação em lote selecionada: seleciona 2 skills e aprova ambas de uma vez, depois reverte ambas para PendingReview
            var umbralDetail = await client.GetFromJsonAsync<JsonElement>("/api/skills/umbral_lance_bolt");
            var umbralVid = umbralDetail.GetProperty("versionId").GetInt64();
            var batchApproveSelected = await PostCsrf("/api/skills/batch-review", new { versionIds = new[] { crimsonVid, umbralVid }, decision = "Approved" });
            Assert.Equal(HttpStatusCode.OK, batchApproveSelected.StatusCode);
            var batchRes = await batchApproveSelected.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, batchRes.GetProperty("updatedCount").GetInt32());

            var batchRevert = await PostCsrf("/api/skills/batch-review", new { versionIds = new[] { crimsonVid, umbralVid }, decision = "PendingReview" });
            Assert.Equal(HttpStatusCode.OK, batchRevert.StatusCode);
            var batchRevertRes = await batchRevert.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, batchRevertRes.GetProperty("updatedCount").GetInt32());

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
