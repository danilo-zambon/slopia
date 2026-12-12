using Slopia.AI;
using Slopia.Core.Classes;
using Slopia.Core.Models;
using Slopia.Server.Persistence;

namespace Slopia.Server.AI;

/// <summary>
/// Worker assíncrono em background que processa a fila de IA local (Ollama/llama.cpp)
/// fora do tick loop de 20 Hz e mantém o pool de itens Raros/Épicos aquecido.
/// </summary>
public sealed class AiWorkerHostedService : BackgroundService
{
    private readonly AiJobDispatcher _dispatcher;
    private readonly IAiContentService _ai;
    private readonly ClassCatalog _classes;
    private readonly WorldDatabase _database;
    private readonly ILogger<AiWorkerHostedService> _logger;
    private readonly Random _rng = new();

    public AiWorkerHostedService(
        AiJobDispatcher dispatcher,
        IAiContentService ai,
        ClassCatalog classes,
        WorldDatabase database,
        ILogger<AiWorkerHostedService> logger)
    {
        _dispatcher = dispatcher;
        _ai = ai;
        _classes = classes;
        _database = database;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var status = await _ai.HealthCheckAsync(stoppingToken);
        _logger.LogInformation("Worker de IA Local iniciado: {Status}", status);

        // Pré-aquece 2 itens Raros no pool inicial se o banco estiver vazio
        if (_database.GetPooledItemCount() < 2)
        {
            _dispatcher.TryEnqueue(new RefillItemPoolJob(LevelBracket: 1, ItemRarity.Raro), "pool:1:Raro");
            _dispatcher.TryEnqueue(new RefillItemPoolJob(LevelBracket: 5, ItemRarity.Epico), "pool:5:Epico");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var job = await _dispatcher.DequeueAsync(stoppingToken);
                await _dispatcher.ProcessJobAsync(job, _ai, _classes, _database, _rng, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Erro ao processar job assíncrono de IA (fallback garantido).");
            }
        }
    }
}
