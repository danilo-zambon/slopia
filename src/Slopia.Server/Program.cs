using Slopia.AI;
using Slopia.Core.Classes;
using Slopia.Core.Sprites;
using Slopia.Server;
using Slopia.Server.AI;
using Slopia.Server.Networking;
using Slopia.Server.Persistence;
using Slopia.Server.World;

var builder = WebApplication.CreateBuilder(args);

var port = Environment.GetEnvironmentVariable("SLOPIA_PORT") ?? "5050";
var legacyDbPath = Path.Combine(AppContext.BaseDirectory, "worlds", "default", "slopia.db");
var organizedDbPath = Path.Combine(AppContext.BaseDirectory, "arquivos", "worlds", "default", "slopia.db");
var dbPath = Environment.GetEnvironmentVariable("SLOPIA_DB_PATH")
    ?? (File.Exists(legacyDbPath) ? legacyDbPath : organizedDbPath);

builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

var aiOptions = AiOptions.FromEnvironment();
builder.Services.AddSingleton(aiOptions);
builder.Services.AddSingleton(_ => PromptRegistry.LoadDefault());
builder.Services.AddHttpClient<ILocalLlmClient, OpenAiCompatibleLlmClient>();
builder.Services.AddSingleton<IAiContentService, LocalAiContentService>();
builder.Services.AddSingleton<AiJobDispatcher>();

builder.Services.AddSingleton(_ => ClassCatalog.LoadDefault());
builder.Services.AddSingleton(_ => new WorldDatabase(dbPath));
builder.Services.AddSingleton<WorldSimulation>();
builder.Services.AddSingleton<WebSocketSessionManager>();
builder.Services.AddHostedService<GameLoopHostedService>();
builder.Services.AddHostedService<AiWorkerHostedService>();

var app = builder.Build();
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(20)
});

app.MapGet("/health", async (
    WorldSimulation world,
    WorldDatabase db,
    IAiContentService ai,
    AiJobDispatcher aiQueue,
    CancellationToken ct) =>
{
    var aiStatus = await ai.HealthCheckAsync(ct);
    return Results.Ok(new
    {
        status = "ok",
        game = "Slopia",
        tick = world.CurrentTick,
        onlinePlayers = world.OnlinePlayerCount,
        activeBattles = world.ActiveBattleCount,
        activeInstances = world.ActiveInstanceCount,
        activeParties = world.ActivePartyCount,
        npcs = world.NpcCount,
        activeCorpses = world.ActiveCorpseCount,
        activeWorldEvent = world.GetActiveWorldEventSummary()?.Title ?? "Nenhum",
        zone = world.Map.ZoneName,
        ai = aiStatus,
        aiPendingJobs = aiQueue.PendingCount,
        bestiaryTemplates = db.GetBestiaryCount(),
        aiItemPoolCount = db.GetPooledItemCount(),
        spriteCoherenceAi = new
        {
            totalAudited = SpriteCoherencePipeline.TotalSpritesAudited,
            totalAnalyses = SpriteCoherencePipeline.TotalAnalysesPerformed,
            totalRegenerations = SpriteCoherencePipeline.TotalRegenerations,
            persistedRegistry = db.GetSpriteAuditStats().PersistedCount,
            llmAuditedRegistry = db.GetSpriteAuditStats().LlmAuditedCount
        }
    });
});

app.Map("/ws", async (HttpContext context, WebSocketSessionManager sessions, CancellationToken ct) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsync("Endpoint WebSocket do Slopia. Conecte via ws://host:porta/ws", ct);
        return;
    }

    using var webSocket = await context.WebSockets.AcceptWebSocketAsync();
    await sessions.HandleConnectionAsync(webSocket, ct);
});

app.Logger.LogInformation("Slopia Dedicated Server ouvindo em http://0.0.0.0:{Port} (WS: /ws | Health: /health)", port);
app.Logger.LogInformation("Banco SQLite (WAL): {DbPath}", dbPath);
app.Logger.LogInformation("IA Local configurada: {Url} (Modelo: {Model} | Enabled: {Enabled})", aiOptions.BaseUrl, aiOptions.Model, aiOptions.Enabled);

app.Run();
