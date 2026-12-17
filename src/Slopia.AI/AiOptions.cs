namespace Slopia.AI;

/// <summary>
/// Perfil fino de inferência enviado por estágio ao runtime de IA Local (Ollama / llama.cpp).
/// Permite alta criatividade no Agente Gerador e precisão cirúrgica no Agente Crítico.
/// </summary>
public sealed record AiGenerationProfile(
    double Temperature,
    double TopP,
    int TopK,
    double RepeatPenalty,
    double PresencePenalty,
    double FrequencyPenalty,
    int MaxTokens,
    int NumCtx,
    int Seed,
    int TimeoutSeconds)
{
    public static AiGenerationProfile ForGenerator(AiOptions opt, int seed) => new(
        Temperature: Math.Clamp(opt.GeneratorTemperature + ((opt.CreativityDial - 0.85) * 0.15), 0.55, 1.15),
        TopP: opt.GeneratorTopP,
        TopK: opt.GeneratorTopK,
        RepeatPenalty: opt.RepeatPenalty,
        PresencePenalty: opt.PresencePenalty,
        FrequencyPenalty: opt.FrequencyPenalty,
        MaxTokens: opt.MaxTokensGenerator,
        NumCtx: opt.NumCtx,
        Seed: seed,
        TimeoutSeconds: opt.CreationTimeoutSeconds);

    public static AiGenerationProfile ForCritic(AiOptions opt, int seed) => new(
        Temperature: opt.CriticTemperature,
        TopP: opt.CriticTopP,
        TopK: opt.CriticTopK,
        RepeatPenalty: Math.Max(1.05, opt.RepeatPenalty - 0.06),
        PresencePenalty: 0.20,
        FrequencyPenalty: 0.15,
        MaxTokens: opt.MaxTokensCritic,
        NumCtx: opt.NumCtx,
        Seed: seed ^ 0x5F3759DF,
        TimeoutSeconds: opt.CreationTimeoutSeconds);
}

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

    // Parâmetros avançados v6.0 para IA de Habilidades de Alta Potência (Gerador -> Crítico)
    public double GeneratorTemperature { get; set; } = 0.90;
    public double CriticTemperature { get; set; } = 0.28;
    public double GeneratorTopP { get; set; } = 0.93;
    public double CriticTopP { get; set; } = 0.85;
    public int GeneratorTopK { get; set; } = 60;
    public int CriticTopK { get; set; } = 30;
    public double RepeatPenalty { get; set; } = 1.18;
    public double PresencePenalty { get; set; } = 0.45;
    public double FrequencyPenalty { get; set; } = 0.35;
    public int MaxTokensGenerator { get; set; } = 4096;
    public int MaxTokensCritic { get; set; } = 3072;
    public int NumCtx { get; set; } = 16384;
    public int CreationTimeoutSeconds { get; set; } = 120;
    public int MaxCritiqueRounds { get; set; } = 2;
    public double CreativityDial { get; set; } = 0.88;
    public bool FullCreationSync { get; set; } = true;

    public static AiOptions FromEnvironment() => new()
    {
        Enabled = !string.Equals(Environment.GetEnvironmentVariable("SLOPIA_AI_ENABLED"), "false", StringComparison.OrdinalIgnoreCase),
        BaseUrl = Environment.GetEnvironmentVariable("SLOPIA_AI_URL") ?? "http://127.0.0.1:11434",
        Model = Environment.GetEnvironmentVariable("SLOPIA_AI_MODEL") ?? "qwen2.5:14b",
        RequestTimeoutSeconds = int.TryParse(Environment.GetEnvironmentVariable("SLOPIA_AI_TIMEOUT"), out var sec) ? Math.Clamp(sec, 5, 180) : 30,
        NumCtx = int.TryParse(Environment.GetEnvironmentVariable("SLOPIA_AI_NUM_CTX"), out var ctx) ? Math.Clamp(ctx, 4096, 32768) : 16384,
        CreationTimeoutSeconds = int.TryParse(Environment.GetEnvironmentVariable("SLOPIA_AI_CREATION_TIMEOUT"), out var cSec) ? Math.Clamp(cSec, 15, 300) : 120,
        MaxCritiqueRounds = int.TryParse(Environment.GetEnvironmentVariable("SLOPIA_AI_CRITIC_ROUNDS"), out var rounds) ? Math.Clamp(rounds, 1, 3) : 2,
        CreativityDial = double.TryParse(Environment.GetEnvironmentVariable("SLOPIA_AI_CREATIVITY"), System.Globalization.CultureInfo.InvariantCulture, out var cr) ? Math.Clamp(cr, 0.2, 1.0) : 0.88,
        FullCreationSync = !string.Equals(Environment.GetEnvironmentVariable("SLOPIA_AI_FULL_CREATION_SYNC"), "false", StringComparison.OrdinalIgnoreCase)
    };
}
