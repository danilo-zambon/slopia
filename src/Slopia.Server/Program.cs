using Slopia.AI;
using Slopia.Core.Classes;
using Slopia.Server;
using Slopia.Server.Networking;
using Slopia.Server.Persistence;
using Slopia.Server.World;

var builder = WebApplication.CreateBuilder(args);

var port = Environment.GetEnvironmentVariable("SLOPIA_PORT") ?? "5050";
var dbPath = Environment.GetEnvironmentVariable("SLOPIA_DB_PATH")
    ?? Path.Combine(AppContext.BaseDirectory, "worlds", "default", "slopia.db");

builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

builder.Services.AddSingleton<IAiContentService, NullAiContentService>();
builder.Services.AddSingleton(_ => ClassCatalog.LoadDefault());
builder.Services.AddSingleton(_ => new WorldDatabase(dbPath));
builder.Services.AddSingleton<WorldSimulation>();
builder.Services.AddSingleton<WebSocketSessionManager>();
builder.Services.AddHostedService<GameLoopHostedService>();

var app = builder.Build();
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(20)
});

app.MapGet("/health", async (WorldSimulation world, IAiContentService ai, CancellationToken ct) =>
{
    var aiStatus = await ai.HealthCheckAsync(ct);
    return Results.Ok(new
    {
        status = "ok",
        game = "Slopia",
        tick = world.CurrentTick,
        onlinePlayers = world.OnlinePlayerCount,
        activeBattles = world.ActiveBattleCount,
        zone = world.Map.ZoneName,
        ai = aiStatus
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

app.Run();
