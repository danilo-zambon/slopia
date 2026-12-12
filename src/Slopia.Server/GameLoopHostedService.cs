using Slopia.Core.Models;
using Slopia.Server.Networking;
using Slopia.Server.World;

namespace Slopia.Server;

/// <summary>
/// Loop autoritativo fixo de 20 ticks/segundo (50 ms/tick).
/// Nunca realiza chamadas síncronas bloqueantes de IA.
/// </summary>
public sealed class GameLoopHostedService : BackgroundService
{
    private readonly WorldSimulation _world;
    private readonly WebSocketSessionManager _sessions;
    private readonly ILogger<GameLoopHostedService> _logger;

    public GameLoopHostedService(
        WorldSimulation world,
        WebSocketSessionManager sessions,
        ILogger<GameLoopHostedService> logger)
    {
        _world = world;
        _sessions = sessions;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMilliseconds(1000.0 / StatsCalculator.BaseTickRateHz);
        using var timer = new PeriodicTimer(interval);

        _logger.LogInformation("Tick loop autoritativo iniciado a {Hz} Hz.", StatsCalculator.BaseTickRateHz);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var outbox = _world.StepTick();
                if (outbox.Count > 0)
                {
                    await _sessions.DispatchOutboxAsync(outbox, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Tick loop autoritativo encerrado.");
        }
    }
}
