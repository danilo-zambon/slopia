namespace Slopia.AI;

/// <summary>
/// Configuração do runtime de IA Local (Ollama / llama.cpp) acessível exclusivamente pelo servidor.
/// Hardware baseline: RTX 5060 Ti 16 GB VRAM -> Qwen2.5-14B-Instruct (Q4_K_M).
/// </summary>
public sealed class AiOptions
{
    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = "http://127.0.0.1:11434";
    public string Model { get; set; } = "qwen2.5:14b";
    public int RequestTimeoutSeconds { get; set; } = 30;
    public int MaxRetries { get; set; } = 1;
    public double Temperature { get; set; } = 0.7;

    public static AiOptions FromEnvironment() => new()
    {
        Enabled = !string.Equals(Environment.GetEnvironmentVariable("SLOPIA_AI_ENABLED"), "false", StringComparison.OrdinalIgnoreCase),
        BaseUrl = Environment.GetEnvironmentVariable("SLOPIA_AI_URL") ?? "http://127.0.0.1:11434",
        Model = Environment.GetEnvironmentVariable("SLOPIA_AI_MODEL") ?? "qwen2.5:14b",
        RequestTimeoutSeconds = int.TryParse(Environment.GetEnvironmentVariable("SLOPIA_AI_TIMEOUT"), out var sec) ? Math.Clamp(sec, 5, 120) : 30
    };
}
