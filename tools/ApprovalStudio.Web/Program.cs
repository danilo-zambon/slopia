using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ApprovalStudio.Web.Models;
using ApprovalStudio.Web.Security;
using ApprovalStudio.Web.Services;
using ApprovalStudio.Web.Storage;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation.Vfx;

namespace ApprovalStudio.Web;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var options = ResolveOptionsFromEnvironment();
        var listenUrl = Environment.GetEnvironmentVariable("SLOPIA_STUDIO_URL") ?? "http://127.0.0.1:5088";
        var app = BuildStudioApp(options, [listenUrl]);

        Console.WriteLine($"[ApprovalStudio.Web] Aplicativo privado iniciado em {listenUrl}");
        Console.WriteLine($"[ApprovalStudio.Web] Usuário bootstrap: {options.AdminUsername} | Banco privado: {Path.Combine(options.PrivateStateDirectory, "studio.db")}");

        var noBrowser = string.Equals(Environment.GetEnvironmentVariable("SLOPIA_STUDIO_NO_BROWSER"), "1", StringComparison.OrdinalIgnoreCase);
        if (!noBrowser)
        {
            app.Lifetime.ApplicationStarted.Register(() => TryOpenUrlInChrome(listenUrl));
        }

        await app.RunAsync();
        return 0;
    }

    private static void TryOpenUrlInChrome(string url)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                string[] chromeCandidates =
                [
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe")
                ];

                var chromeExe = chromeCandidates.FirstOrDefault(File.Exists);
                if (chromeExe is not null)
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = chromeExe,
                        Arguments = $"\"{url}\"",
                        UseShellExecute = false
                    });
                    return;
                }
            }

            // Fallback: abre no navegador padrão do sistema
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ApprovalStudio.Web] Aviso: não foi possível abrir o navegador automaticamente ({ex.Message}). Acesse manualmente: {url}");
        }
    }

    public static WebApplication BuildStudioApp(StudioWebOptions options, string[]? urls = null)
    {
        Directory.CreateDirectory(options.PrivateStateDirectory);
        Directory.CreateDirectory(options.ReleasesDirectory);

        var dbPath = Path.Combine(options.PrivateStateDirectory, "studio.db");
        var store = new StudioStateStore(dbPath);
        var auth = new StudioAuthService(dbPath);
        auth.EnsureBootstrapAdmin(options.AdminUsername, options.AdminPassword);

        var basePayload = ContentBundleCompiler.ReadDirectoryPayload(options.DataDirectory);
        store.SyncInitialContent(basePayload, options.PrivateReferencesDirectory);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            WebRootPath = ResolveWebRootPath()
        });
        if (urls is { Length: > 0 })
            builder.WebHost.UseUrls(urls);

        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            o.SerializerOptions.PropertyNameCaseInsensitive = true;
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(store);
        builder.Services.AddSingleton(auth);
        builder.Services.AddSingleton(basePayload);
        builder.Services.AddSingleton<SkillInspectionService>();
        builder.Services.AddSingleton<StudioWorkflowService>();
        builder.Services.AddSingleton<TrainingArenaService>();
        builder.Services.AddSingleton<StudioPublishingService>();
        builder.Services.AddSingleton<WorldViewerService>();

        var app = builder.Build();

        // Cabeçalhos de segurança e isolamento privado (sem cache de dossiês privados)
        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["X-Frame-Options"] = "DENY";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            ctx.Response.Headers["Cache-Control"] = "no-store";

            var path = ctx.Request.Path.Value ?? "/";
            var isApi = path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase);
            var isAuthOpen = path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase)
                || path.Equals("/api/auth/status", StringComparison.OrdinalIgnoreCase);

            if (isApi && !isAuthOpen)
            {
                var token = ctx.Request.Cookies[StudioAuthService.SessionCookieName];
                var session = auth.ValidateSessionToken(token);
                if (session is null)
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await ctx.Response.WriteAsJsonAsync(new { error = "Autenticação obrigatória no Approval Studio privado." });
                    return;
                }

                if (HttpMethods.IsPost(ctx.Request.Method) ||
                    HttpMethods.IsPut(ctx.Request.Method) ||
                    HttpMethods.IsDelete(ctx.Request.Method))
                {
                    var csrfHeader = ctx.Request.Headers[StudioAuthService.CsrfHeaderName].FirstOrDefault();
                    if (!string.Equals(csrfHeader, session.CsrfToken, StringComparison.Ordinal))
                    {
                        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                        await ctx.Response.WriteAsJsonAsync(new { error = "Token CSRF inválido ou ausente." });
                        return;
                    }
                }

                ctx.Items["StudioSession"] = session;
            }

            await next();
        });

        app.UseDefaultFiles();
        app.UseStaticFiles();

        MapAuthEndpoints(app);
        MapVfxEndpoints(app);
        MapSkillBasicEndpoints(app);
        MapWorkflowEndpoints(app);
        MapArenaAndPublishingEndpoints(app);
        MapWorldViewerEndpoints(app);

        return app;
    }

    private static void MapWorldViewerEndpoints(WebApplication app)
    {
        app.MapGet("/world-viewer", () => Results.Redirect("/world-viewer.html"));

        app.MapGet("/api/world-viewer/summary", (WorldViewerService viewer) =>
            Results.Ok(viewer.GetSummary()));

        app.MapGet("/api/world-viewer/floor/{z:int}", (int z, bool? routes, bool? difficulty, bool? heatmap, WorldViewerService viewer) =>
        {
            var png = viewer.RenderFloorPngBytes(
                (sbyte)Math.Clamp(z, Slopia.Simulation.WorldGrid3D.MinZ, Slopia.Simulation.WorldGrid3D.MaxZ),
                routes ?? true,
                difficulty ?? true,
                heatmap ?? true);
            return Results.File(png, "image/png");
        });
    }

    private static void MapAuthEndpoints(WebApplication app)
    {
        app.MapGet("/api/auth/status", (HttpContext ctx, StudioAuthService auth) =>
        {
            var token = ctx.Request.Cookies[StudioAuthService.SessionCookieName];
            var session = auth.ValidateSessionToken(token);
            if (session is null)
                return Results.Ok(new { authenticated = false });

            return Results.Ok(new
            {
                authenticated = true,
                username = session.Username,
                role = session.Role,
                csrfToken = session.CsrfToken,
                expiresAtUtc = session.ExpiresAtUtc
            });
        });

        app.MapPost("/api/auth/login", (LoginRequest req, HttpContext ctx, StudioAuthService auth) =>
        {
            var (ok, rawToken, session) = auth.TryLogin(req.Username, req.Password);
            if (!ok || rawToken is null || session is null)
                return Results.Json(new { error = "Credenciais inválidas." }, statusCode: StatusCodes.Status401Unauthorized);

            ctx.Response.Cookies.Append(StudioAuthService.SessionCookieName, rawToken, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Secure = ctx.Request.IsHttps,
                Path = "/",
                Expires = session.ExpiresAtUtc
            });

            return Results.Ok(new
            {
                authenticated = true,
                username = session.Username,
                role = session.Role,
                csrfToken = session.CsrfToken,
                expiresAtUtc = session.ExpiresAtUtc
            });
        });

        app.MapPost("/api/auth/logout", (HttpContext ctx, StudioAuthService auth) =>
        {
            var token = ctx.Request.Cookies[StudioAuthService.SessionCookieName];
            auth.RevokeSessionToken(token);
            ctx.Response.Cookies.Delete(StudioAuthService.SessionCookieName);
            return Results.Ok(new { authenticated = false });
        });
    }

    private static void MapVfxEndpoints(WebApplication app)
    {
        app.MapPost("/api/vfx/render", (VfxRenderRequest req) =>
        {
            var frameSize = Math.Clamp(req.FrameSize <= 0 ? 64 : req.FrameSize, 16, 128);
            var sheet = ProceduralSkillVfxSynthesizer.SynthesizePhaseSheet(req.Visual, req.Phase, frameSize);
            return Results.Ok(new
            {
                width = sheet.Width,
                height = sheet.Height,
                frameSize = sheet.FrameSize,
                frameCount = sheet.FrameCount,
                frameDurationMs = Math.Max(30, (int)req.Visual.FrameDurationMs),
                visualSignature = VisualSignatureFingerprinter.ComputeCanonicalFingerprint(req.Visual),
                rgbaBase64 = Convert.ToBase64String(sheet.RgbaPixels)
            });
        });
    }

    private static void MapSkillBasicEndpoints(WebApplication app)
    {
        app.MapGet("/api/catalog/metadata", (SkillInspectionService inspector) =>
            Results.Ok(inspector.GetCatalogMetadata()));

        app.MapGet("/api/skills/summary", (StudioStateStore store) =>
        {
            var latest = store.GetLatestSkillVersions();
            var refs = store.GetAllPrivateReferences();
            return Results.Ok(new
            {
                totalSkills = latest.Count,
                totalPrivateReferences = refs.Count,
                skills = latest.Select(v => new
                {
                    v.VersionId,
                    v.SkillId,
                    v.VersionNumber,
                    v.Status,
                    v.ApprovalCategory,
                    v.Grade,
                    v.PowerIndex,
                    v.IsWithinBand,
                    v.IsPublished,
                    privateRef = refs.TryGetValue(v.SkillId, out var r) ? r : null
                })
            });
        });

        app.MapGet("/api/skills", (
            string? anime,
            string? character,
            string? individuality,
            string? tree,
            PowerGrade? rarity,
            ReviewStatus? status,
            string? origin,
            string? q,
            ItemRarity? itemRarity,
            SkillInspectionService inspector) =>
        {
            var list = inspector.ListSkills(new SkillFilterQuery(anime, character, individuality, tree, rarity, status, origin, q, itemRarity));
            return Results.Ok(new { total = list.Count, items = list });
        });

        app.MapGet("/api/skills/{skillId}", (string skillId, long? versionId, SkillInspectionService inspector) =>
        {
            var dto = inspector.InspectSkill(skillId, versionId);
            return dto is null ? Results.NotFound(new { error = $"Skill '{skillId}' não encontrada." }) : Results.Ok(dto);
        });

        app.MapGet("/api/skills/{skillId}/versions", (string skillId, StudioStateStore store) =>
        {
            var history = store.GetSkillVersionHistory(skillId);
            return Results.Ok(new { skillId, versions = history });
        });
    }

    private static void MapWorkflowEndpoints(WebApplication app)
    {
        app.MapPost("/api/skills/validate-draft", (SkillSaveRequest req, SkillInspectionService inspector) =>
        {
            var verdict = inspector.EvaluateDraft(req.Skill, req.GlossaryEntries, req.PrivateReference);
            return Results.Ok(new
            {
                verdict,
                visualSignature = VisualSignatureFingerprinter.ComputeCanonicalFingerprint(req.Skill.Visual)
            });
        });

        app.MapPost("/api/skills", (SkillSaveRequest req, HttpContext ctx, StudioWorkflowService wf) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            var (ok, err, created) = wf.SaveSkillVersion(req, session.Username, isCreation: true);
            return ok ? Results.Ok(created) : Results.BadRequest(new { error = err });
        });

        app.MapPut("/api/skills/{skillId}", (string skillId, SkillSaveRequest req, HttpContext ctx, StudioWorkflowService wf) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            var normalized = req with { Skill = req.Skill with { Id = skillId } };
            var (ok, err, updated) = wf.SaveSkillVersion(normalized, session.Username, isCreation: false);
            return ok ? Results.Ok(updated) : Results.BadRequest(new { error = err });
        });

        app.MapPost("/api/skills/{skillId}/versions/{versionId:long}/review", (
            string skillId, long versionId, SkillReviewRequest req, HttpContext ctx, StudioWorkflowService wf) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            var (ok, err, updated) = wf.ReviewSkillVersion(skillId, versionId, req, session.Username);
            return ok ? Results.Ok(updated) : Results.BadRequest(new { error = err, skill = updated });
        });

        app.MapPost("/api/skills/batch-approve", (BatchSkillApprovalRequest req, HttpContext ctx, StudioWorkflowService wf) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            var (ok, err, count) = wf.BatchApproveSkills(req, session.Username);
            return ok ? Results.Ok(new { approvedCount = count }) : Results.BadRequest(new { error = err });
        });

        app.MapPost("/api/skills/batch-review", (BatchSkillReviewRequest req, HttpContext ctx, StudioWorkflowService wf) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            var result = wf.BatchReviewSelectedSkills(req, session.Username);
            return result.Ok ? Results.Ok(result) : Results.BadRequest(new { error = result.Error, result });
        });

        app.MapPost("/api/skills/{skillId}/versions/{versionId:long}/suggest", async (
            string skillId, long versionId, SkillSuggestionRequest req, HttpContext ctx, StudioWorkflowService wf, CancellationToken ct) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            var (ok, err, newVer, diff) = await wf.SuggestAndReformulateAsync(skillId, versionId, req, session.Username, ct);
            return ok ? Results.Ok(new { newVersion = newVer, diff }) : Results.BadRequest(new { error = err });
        });

        app.MapGet("/api/skills/{skillId}/diff", (string skillId, long fromVersionId, long toVersionId, StudioWorkflowService wf) =>
        {
            var diff = wf.ComputeDiff(skillId, fromVersionId, toVersionId);
            return diff is null ? Results.NotFound(new { error = "Versões não encontradas para comparação." }) : Results.Ok(diff);
        });

        app.MapGet("/api/ai-queue", (string? status, StudioStateStore store) =>
        {
            ReviewStatus? parsed = Enum.TryParse<ReviewStatus>(status, true, out var st) ? st : null;
            var items = store.ListIndividualityQueue(parsed);
            return Results.Ok(new { total = items.Count, items });
        });

        app.MapPost("/api/ai-queue/{queueId:long}/review", (long queueId, SkillReviewRequest req, HttpContext ctx, StudioStateStore store) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            if (req.Decision is not (ReviewStatus.Approved or ReviewStatus.Rejected or ReviewStatus.Deferred))
                return Results.BadRequest(new { error = "Decisão inválida. Use Approved, Rejected ou Deferred." });

            var updated = store.ReviewIndividualityQueueItem(queueId, req.Decision, session.Username, req.Notes);
            return updated ? Results.Ok(new { queueId, decision = req.Decision }) : Results.NotFound(new { error = "Item não encontrado na fila." });
        });

        app.MapGet("/api/nodes", (StudioStateStore store, PackedBundlePayload basePayload) =>
        {
            var reviews = store.GetAllNodeReviews();
            var defs = (basePayload.ConstellationNodes ?? []).ToDictionary(n => n.NodeId, StringComparer.Ordinal);
            var glossary = new GlossaryCatalog(basePayload.Locale, basePayload.Glossary);

            return Results.Ok(new
            {
                total = reviews.Count,
                nodes = reviews.Select(r =>
                {
                    defs.TryGetValue(r.NodeId, out var d);
                    return new
                    {
                        r.NodeId,
                        name = d is not null ? glossary.Resolve(d.NameKey) : r.NodeId,
                        description = d is not null ? glossary.Resolve(d.DescriptionKey) : "",
                        r.PowerSourceId,
                        r.Ring,
                        r.IsBridgeNode,
                        r.GrantedSkillId,
                        r.ApprovalCategory,
                        requiresIndividualApproval = SkillInspectionService.RequiresOneByOneApproval(r.ApprovalCategory),
                        r.Status,
                        r.ReviewedBy,
                        r.ReviewedAtUtc,
                        bonusMaxHp = d?.BonusMaxHp ?? 0,
                        bonusMaxResource = d?.BonusMaxResource ?? 0,
                        bonusAttackPower = d?.BonusAttackPower ?? 0
                    };
                })
            });
        });

        app.MapPost("/api/nodes/{nodeId}/review", (string nodeId, SkillReviewRequest req, HttpContext ctx, StudioWorkflowService wf) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            var (ok, err, updated) = wf.ReviewConstellationNode(nodeId, req.Decision, session.Username);
            return ok ? Results.Ok(updated) : Results.BadRequest(new { error = err });
        });

        app.MapPost("/api/nodes/batch-approve", (BatchNodeApprovalRequest req, HttpContext ctx, StudioWorkflowService wf) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            var (ok, err, count) = wf.BatchApproveNodes(req, session.Username);
            return ok ? Results.Ok(new { approvedCount = count }) : Results.BadRequest(new { error = err });
        });
    }

    private static void MapArenaAndPublishingEndpoints(WebApplication app)
    {
        app.MapPost("/api/arena/run", (ArenaTestRequest req, TrainingArenaService arena) =>
        {
            try
            {
                var result = arena.RunArenaScenario(req);
                return Results.Ok(result);
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        app.MapGet("/api/publish/readiness", (StudioPublishingService pub) =>
            Results.Ok(pub.EvaluateReadiness()));

        app.MapGet("/api/publish/releases", (StudioStateStore store) =>
            Results.Ok(new { releases = store.GetReleases() }));

        app.MapPost("/api/publish", (PublishRequest? req, HttpContext ctx, StudioPublishingService pub) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            var result = pub.PublishAtomic(session.Username, req?.Summary);
            return result.Success ? Results.Ok(result) : Results.BadRequest(result);
        });

        app.MapPost("/api/publish/rollback/{releaseNumber:int}", (int releaseNumber, HttpContext ctx, StudioPublishingService pub) =>
        {
            var session = (StudioSessionInfo)ctx.Items["StudioSession"]!;
            var result = pub.RollbackToRelease(releaseNumber, session.Username);
            return result.Success ? Results.Ok(result) : Results.BadRequest(result);
        });

        app.MapGet("/api/art/samples", () =>
            Results.Ok(new
            {
                paletteSize = MasterPalette216.Instance.Colors.Count,
                samples = ArtSampleSheetGenerator.GenerateReviewSamples()
            }));
    }

    public static StudioWebOptions ResolveOptionsFromEnvironment()
    {
        var repoRoot = ResolveRepoRoot();
        var dataDir = Environment.GetEnvironmentVariable("SLOPIA_DATA_DIR") ?? Path.Combine(repoRoot, "data");
        var privRefDir = Environment.GetEnvironmentVariable("SLOPIA_PRIVATE_REFS_DIR")
            ?? Path.Combine(repoRoot, "tools", "ApprovalStudio", "private-references");
        var privStateDir = Environment.GetEnvironmentVariable("SLOPIA_STUDIO_STATE_DIR")
            ?? Path.Combine(repoRoot, "tools", "ApprovalStudio.Web", "private-state");
        var bundleOut = Environment.GetEnvironmentVariable("SLOPIA_BUNDLE_OUT")
            ?? Path.Combine(dataDir, "bundles", "world_v1.pak");
        var releasesDir = Environment.GetEnvironmentVariable("SLOPIA_RELEASES_DIR")
            ?? Path.Combine(dataDir, "bundles", "releases");

        var adminUser = Environment.GetEnvironmentVariable("SLOPIA_STUDIO_ADMIN_USER") ?? "danilo";
        var adminPass = Environment.GetEnvironmentVariable("SLOPIA_STUDIO_ADMIN_PASS") ?? "1234";
        var ollamaUrl = Environment.GetEnvironmentVariable("SLOPIA_OLLAMA_URL");
        var ollamaModel = Environment.GetEnvironmentVariable("SLOPIA_OLLAMA_MODEL") ?? "qwen2.5:14b";

        return new StudioWebOptions(dataDir, privRefDir, privStateDir, bundleOut, releasesDir, adminUser, adminPass, ollamaUrl, ollamaModel);
    }

    private static string ResolveRepoRoot()
    {
        string[] roots = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
        foreach (var root in roots)
        {
            var dir = new DirectoryInfo(root);
            for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Slopia.sln")))
                    return dir.FullName;
            }
        }
        return Directory.GetCurrentDirectory();
    }

    private static string ResolveWebRootPath()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "wwwroot"),
            Path.Combine(ResolveRepoRoot(), "tools", "ApprovalStudio.Web", "wwwroot")
        };
        foreach (var c in candidates)
        {
            if (Directory.Exists(c))
                return c;
        }
        return candidates[^1];
    }

    public sealed record LoginRequest(string Username, string Password);
    public sealed record VfxRenderRequest(SkillVisualSpec Visual, SkillVfxRenderPhase Phase = SkillVfxRenderPhase.Combined, int FrameSize = 64);
    public sealed record PublishRequest(string? Summary = null);
}
