using System.Net.Http.Json;
using System.Text.Json;

namespace Slopia.AI;

public interface ILocalLlmClient
{
    Task<(bool Available, string Detail)> CheckHealthAsync(CancellationToken ct = default);
    Task<string?> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct = default);

    Task<string?> CompleteJsonAsync(
        string systemPrompt,
        string userPrompt,
        AiGenerationProfile profile,
        CancellationToken ct = default) => CompleteJsonAsync(systemPrompt, userPrompt, ct);

    /// <summary>
    /// Transmite tokens SSE em tempo real (Ollama / OpenAI /v1/chat/completions com stream=true).
    /// Retorna o texto completo acumulado ou null se offline/falha (acionando fallback determinístico).
    /// </summary>
    Task<string?> StreamTextAsync(
        string systemPrompt,
        string userPrompt,
        Func<string, Task> onTokenDelta,
        CancellationToken ct = default) => Task.FromResult<string?>(null);
}

/// <summary>
/// Cliente HTTP para runtime de IA local compatível com OpenAI / Ollama (/v1/chat/completions).
/// Suporta perfis avançados de inferência (temperature, top_p, top_k, repeat_penalty, presence/frequency_penalty, num_ctx, seed).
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
        _http.Timeout = TimeSpan.FromSeconds(Math.Clamp(Math.Max(options.RequestTimeoutSeconds, options.CreationTimeoutSeconds), 10, 300));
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
                return (true, $"IA Local pronta em {baseUrl} (modelo: {_options.Model}, ctx: {_options.NumCtx}).");
            }

            return (false, $"Runtime local respondeu HTTP {(int)resp.StatusCode} (usando Fallback Procedural).");
        }
        catch
        {
            return (false, $"Ollama/llama.cpp offline em {_options.BaseUrl} (usando Fallback Procedural).");
        }
    }

    public Task<string?> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct = default) =>
        CompleteJsonAsync(
            systemPrompt,
            userPrompt,
            new AiGenerationProfile(
                _options.Temperature,
                0.90,
                40,
                1.10,
                0.20,
                0.15,
                2048,
                _options.NumCtx,
                0,
                _options.RequestTimeoutSeconds),
            ct);

    public async Task<string?> CompleteJsonAsync(
        string systemPrompt,
        string userPrompt,
        AiGenerationProfile profile,
        CancellationToken ct = default)
    {
        if (!_options.Enabled)
            return null;

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(profile.TimeoutSeconds, 5, 300)));

            var endpoint = $"{_options.BaseUrl.TrimEnd('/')}/v1/chat/completions";
            var payload = new
            {
                model = _options.Model,
                temperature = profile.Temperature,
                top_p = profile.TopP,
                presence_penalty = profile.PresencePenalty,
                frequency_penalty = profile.FrequencyPenalty,
                max_tokens = profile.MaxTokens,
                seed = profile.Seed != 0 ? profile.Seed : (int?)null,
                response_format = new { type = "json_object" },
                options = new
                {
                    top_k = profile.TopK,
                    repeat_penalty = profile.RepeatPenalty,
                    num_ctx = profile.NumCtx,
                    temperature = profile.Temperature,
                    top_p = profile.TopP,
                    seed = profile.Seed != 0 ? profile.Seed : (int?)null
                },
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                }
            };

            using var resp = await _http.PostAsJsonAsync(endpoint, payload, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
                return null;

            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(timeoutCts.Token), cancellationToken: timeoutCts.Token);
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

    public async Task<string?> StreamTextAsync(
        string systemPrompt,
        string userPrompt,
        Func<string, Task> onTokenDelta,
        CancellationToken ct = default)
    {
        if (!_options.Enabled)
            return null;

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.RequestTimeoutSeconds, 8, 90)));

            var endpoint = $"{_options.BaseUrl.TrimEnd('/')}/v1/chat/completions";
            var payload = new
            {
                model = _options.Model,
                temperature = _options.Temperature,
                stream = true,
                max_tokens = 240,
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                }
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(payload)
            };
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
                return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(timeoutCts.Token);
            using var reader = new StreamReader(stream);
            var full = new System.Text.StringBuilder();

            while (!timeoutCts.IsCancellationRequested && await reader.ReadLineAsync(timeoutCts.Token) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                    continue;
                var jsonPart = line[5..].Trim();
                if (jsonPart == "[DONE]")
                    break;

                try
                {
                    using var doc = JsonDocument.Parse(jsonPart);
                    var delta = doc.RootElement.GetProperty("choices")[0].GetProperty("delta");
                    if (delta.TryGetProperty("content", out var contentEl))
                    {
                        var token = contentEl.GetString();
                        if (!string.IsNullOrEmpty(token))
                        {
                            full.Append(token);
                            await onTokenDelta(token);
                        }
                    }
                }
                catch
                {
                    // Ignora fragmento SSE incompleto
                }
            }

            return full.Length > 0 ? full.ToString() : null;
        }
        catch
        {
            return null;
        }
    }
}
