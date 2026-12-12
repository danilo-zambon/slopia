using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Slopia.AI;

public interface ILocalLlmClient
{
    Task<(bool Available, string Detail)> CheckHealthAsync(CancellationToken ct = default);
    Task<string?> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct = default);
}

/// <summary>
/// Cliente HTTP para runtime de IA local compatível com OpenAI (Ollama / llama.cpp server).
/// Nunca lança exceções não tratadas para o loop do servidor; falhas retornam null para fallback limpo.
/// </summary>
public sealed class OpenAiCompatibleLlmClient : ILocalLlmClient
{
    private readonly HttpClient _http;
    private readonly AiOptions _options;

    public OpenAiCompatibleLlmClient(HttpClient http, AiOptions options)
    {
        _http = http;
        _options = options;
        _http.Timeout = TimeSpan.FromSeconds(Math.Clamp(options.RequestTimeoutSeconds, 5, 120));
    }

    public async Task<(bool Available, string Detail)> CheckHealthAsync(CancellationToken ct = default)
    {
        if (!_options.Enabled)
            return (false, "IA Local desabilitada por configuração (modo Fallback Procedural).");

        try
        {
            using var shortCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            shortCts.CancelAfter(TimeSpan.FromSeconds(2));

            var baseUrl = _options.BaseUrl.TrimEnd('/');
            using var resp = await _http.GetAsync($"{baseUrl}/v1/models", shortCts.Token);
            if (resp.IsSuccessStatusCode)
            {
                return (true, $"IA Local pronta em {baseUrl} (modelo: {_options.Model}).");
            }

            return (false, $"Runtime local respondeu HTTP {(int)resp.StatusCode} (usando Fallback Procedural).");
        }
        catch
        {
            return (false, $"Ollama/llama.cpp offline em {_options.BaseUrl} (usando Fallback Procedural).");
        }
    }

    public async Task<string?> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct = default)
    {
        if (!_options.Enabled)
            return null;

        try
        {
            var endpoint = $"{_options.BaseUrl.TrimEnd('/')}/v1/chat/completions";
            var payload = new
            {
                model = _options.Model,
                temperature = _options.Temperature,
                response_format = new { type = "json_object" },
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                }
            };

            using var resp = await _http.PostAsJsonAsync(endpoint, payload, ct);
            if (!resp.IsSuccessStatusCode)
                return null;

            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var content = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();

            return ExtractRawJson(content);
        }
        catch
        {
            return null;
        }
    }

    public static string? ExtractRawJson(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var trimmed = raw.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewLine = trimmed.IndexOf('\n');
            if (firstNewLine > 0)
                trimmed = trimmed[(firstNewLine + 1)..];
            var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (lastFence >= 0)
                trimmed = trimmed[..lastFence];
            trimmed = trimmed.Trim();
        }

        var firstBrace = trimmed.IndexOf('{');
        var lastBrace = trimmed.LastIndexOf('}');
        if (firstBrace >= 0 && lastBrace > firstBrace)
            return trimmed[firstBrace..(lastBrace + 1)];

        return trimmed;
    }
}
