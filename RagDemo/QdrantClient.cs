using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace RagDemo;

public sealed class QdrantClient
{
    private readonly AppSettings _settings;
    private readonly HttpClient _httpClient;
    private readonly ILogger<QdrantClient> _logger;

    public QdrantClient(AppSettings settings, HttpClient httpClient, ILogger<QdrantClient> logger)
    {
        _settings = settings;
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task EnsureCollectionAsync(int vectorSize)
    {
        var endpoint = BuildCollectionEndpoint();
        var body = new
        {
            vectors = new
            {
                size = vectorSize,
                distance = "Cosine"
            }
        };

        using var response = await _httpClient.PutAsJsonAsync(endpoint, body);

        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.BadRequest || response.StatusCode == HttpStatusCode.Conflict)
        {
            // Qdrant may return 400/409 when the collection already exists.
            return;
        }

        response.EnsureSuccessStatusCode();
    }

    public async Task UpsertAsync(IReadOnlyList<(ApplicantChunk Chunk, float[] Vector)> chunks)
    {
        var endpoint = $"{BuildCollectionEndpoint()}/points?wait=true";
        var points = chunks.Select(c => new
        {
            id = ToPointId(c.Chunk.Id),
            vector = c.Vector,
            payload = new
            {
                id = c.Chunk.Id,
                entryId = c.Chunk.EntryId,
                category = c.Chunk.Category,
                title = c.Chunk.Title,
                content = c.Chunk.Content,
                tags = c.Chunk.Tags,
                years = c.Chunk.Years,
                recencyYears = c.Chunk.RecencyYears
            }
        });

        using var response = await _httpClient.PutAsJsonAsync(endpoint, new { points });
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException($"Qdrant upsert failed with {(int)response.StatusCode}: {body}");
        }
    }

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(float[] queryVector, int topK)
    {
        var queryEndpoint = $"{BuildCollectionEndpoint()}/points/query";
        var queryBody = new
        {
            query = queryVector,
            limit = topK,
            with_payload = true
        };

        using var queryResponse = await _httpClient.PostAsJsonAsync(queryEndpoint, queryBody);

        if (queryResponse.IsSuccessStatusCode)
        {
            return await ParseSearchResponse(queryResponse);
        }

        _logger.LogInformation("Falling back to legacy Qdrant search endpoint.");

        var searchEndpoint = $"{BuildCollectionEndpoint()}/points/search";
        var searchBody = new
        {
            vector = queryVector,
            limit = topK,
            with_payload = true
        };

        using var fallbackResponse = await _httpClient.PostAsJsonAsync(searchEndpoint, searchBody);
        fallbackResponse.EnsureSuccessStatusCode();

        return await ParseSearchResponse(fallbackResponse);
    }

    private async Task<IReadOnlyList<SearchHit>> ParseSearchResponse(HttpResponseMessage response)
    {
        var content = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(content);

        if (!json.RootElement.TryGetProperty("result", out var resultElement))
        {
            return [];
        }

        JsonElement pointsElement;
        if (resultElement.ValueKind == JsonValueKind.Array)
        {
            pointsElement = resultElement;
        }
        else if (resultElement.ValueKind == JsonValueKind.Object && resultElement.TryGetProperty("points", out var nestedPoints) && nestedPoints.ValueKind == JsonValueKind.Array)
        {
            pointsElement = nestedPoints;
        }
        else
        {
            return [];
        }

        var hits = new List<SearchHit>();

        foreach (var point in pointsElement.EnumerateArray())
        {
            if (!point.TryGetProperty("score", out var scoreElement))
            {
                continue;
            }

            if (!point.TryGetProperty("payload", out var payload))
            {
                continue;
            }

            var id = payload.GetProperty("id").GetString() ?? Guid.NewGuid().ToString("N");
            var entryId = payload.GetProperty("entryId").GetString() ?? string.Empty;
            var category = payload.GetProperty("category").GetString() ?? "unknown";
            var title = payload.GetProperty("title").GetString() ?? "Untitled";
            var contentText = payload.GetProperty("content").GetString() ?? string.Empty;

            string[] tags;
            if (payload.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
            {
                tags = tagsEl.EnumerateArray().Select(t => t.GetString() ?? string.Empty).Where(t => t.Length > 0).ToArray();
            }
            else
            {
                tags = [];
            }

            var years = payload.TryGetProperty("years", out var yearsEl) ? yearsEl.GetInt32() : 0;
            var recencyYears = payload.TryGetProperty("recencyYears", out var recencyEl) ? recencyEl.GetInt32() : 0;

            var hit = new SearchHit(
                Id: id,
                Score: scoreElement.GetDouble(),
                Chunk: new ApplicantChunk(id, entryId, category, title, contentText, tags, years, recencyYears));

            hits.Add(hit);
        }

        return hits;
    }

    private static ulong ToPointId(string source)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(source));
        return BitConverter.ToUInt64(bytes, 0);
    }

    private string BuildCollectionEndpoint()
    {
        return $"{_settings.QdrantBaseUrl.TrimEnd('/')}/collections/{_settings.CollectionName}";
    }
}
