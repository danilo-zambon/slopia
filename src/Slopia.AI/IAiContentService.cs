namespace Slopia.AI;

/// <summary>
/// Contrato base para a camada de IA Local (Ollama / llama.cpp) a ser implementada na Fase 3.
/// Acessível exclusivamente pelo Slopia.Server e sempre executada de forma assíncrona.
/// </summary>
public interface IAiContentService
{
    bool IsAvailable { get; }
    Task<string> HealthCheckAsync(CancellationToken cancellationToken = default);
}

public sealed class NullAiContentService : IAiContentService
{
    public bool IsAvailable => false;

    public Task<string> HealthCheckAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult("IA Local desativada (Fase 1 — Vertical Slice).");
}
