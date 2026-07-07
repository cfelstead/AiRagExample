using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace RagDemo;

public sealed class OllamaClient
{
    private readonly AppSettings _settings;
    private readonly HttpClient _httpClient;
    private readonly ILogger<OllamaClient> _logger;

    public OllamaClient(AppSettings settings, HttpClient httpClient, ILogger<OllamaClient> logger)
    {
        _settings = settings;
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<float[]> EmbedAsync(string input)
    {
        var endpoint = $"{_settings.OllamaBaseUrl.TrimEnd('/')}/api/embed";

        var embedRequest = new
        {
            model = _settings.EmbeddingModel,
            input = new[] { input }
        };

        using var response = await _httpClient.PostAsJsonAsync(endpoint, embedRequest);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            ThrowIfModelMissing(response.StatusCode, body, _settings.EmbeddingModel, "embedding");

            // Compatibility fallback for older Ollama builds.
            return await EmbedLegacyAsync(input);
        }

        var payload = await response.Content.ReadFromJsonAsync<EmbedResponse>();
        var vector = payload?.embeddings?.FirstOrDefault();

        if (vector is null || vector.Length == 0)
        {
            throw new InvalidOperationException("Embedding response was empty.");
        }

        return vector;
    }

    public async Task<string> ChatAsync(string prompt)
    {
        var endpoint = $"{_settings.OllamaBaseUrl.TrimEnd('/')}/api/chat";

        var request = new
        {
            model = _settings.ChatModel,
            stream = false,
            messages = new[]
            {
                new { role = "system", content = "You are an assistant that evaluates a candidate profile against a job description and only uses provided evidence." },
                new { role = "user", content = prompt }
            }
        };

        using var response = await _httpClient.PostAsJsonAsync(endpoint, request);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            ThrowIfModelMissing(response.StatusCode, body, _settings.ChatModel, "chat");
            throw new HttpRequestException($"Ollama chat request failed with {(int)response.StatusCode}: {body}");
        }

        var payload = await response.Content.ReadFromJsonAsync<ChatResponse>();
        return payload?.message?.content?.Trim() ?? "No response generated.";
    }

    private async Task<float[]> EmbedLegacyAsync(string input)
    {
        var endpoint = $"{_settings.OllamaBaseUrl.TrimEnd('/')}/api/embeddings";

        var requestJson = JsonSerializer.Serialize(new
        {
            model = _settings.EmbeddingModel,
            prompt = input
        });

        using var response = await _httpClient.PostAsync(endpoint, new StringContent(requestJson, Encoding.UTF8, "application/json"));
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            ThrowIfModelMissing(response.StatusCode, body, _settings.EmbeddingModel, "embedding");
            throw new HttpRequestException($"Ollama legacy embedding request failed with {(int)response.StatusCode}: {body}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync();
        using var json = await JsonDocument.ParseAsync(stream);

        if (!json.RootElement.TryGetProperty("embedding", out var embeddingElement))
        {
            throw new InvalidOperationException("Legacy embedding response did not contain an embedding field.");
        }

        var embedding = embeddingElement.EnumerateArray().Select(x => x.GetSingle()).ToArray();
        if (embedding.Length == 0)
        {
            throw new InvalidOperationException("Legacy embedding response was empty.");
        }

        _logger.LogInformation("Used legacy Ollama embedding endpoint compatibility path.");
        return embedding;
    }

    private static void ThrowIfModelMissing(System.Net.HttpStatusCode statusCode, string body, string modelName, string operation)
    {
        if (statusCode != System.Net.HttpStatusCode.NotFound)
        {
            return;
        }

        var text = body.ToLowerInvariant();
        if (!text.Contains("model") || !text.Contains("not found"))
        {
            return;
        }

        throw new InvalidOperationException(
            $"Ollama {operation} model '{modelName}' is not installed. Pull it first with: ollama pull {modelName}. " +
            "If using Docker Compose, run the ollama-setup service.");
    }

    private sealed class EmbedResponse
    {
        public float[][]? embeddings { get; init; }
    }

    private sealed class ChatResponse
    {
        public ChatMessage? message { get; init; }
    }

    private sealed class ChatMessage
    {
        public string? content { get; init; }
    }
}
