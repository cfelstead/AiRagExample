using System.Text;
using Microsoft.Extensions.Logging;

namespace RagDemo;

public sealed class RagWorkflow
{
    private readonly AppSettings _settings;
    private readonly OllamaClient _ollamaClient;
    private readonly QdrantClient _qdrantClient;
    private readonly ILogger<RagWorkflow> _logger;

    public RagWorkflow(AppSettings settings, OllamaClient ollamaClient, QdrantClient qdrantClient, ILogger<RagWorkflow> logger)
    {
        _settings = settings;
        _ollamaClient = ollamaClient;
        _qdrantClient = qdrantClient;
        _logger = logger;
    }

    public async Task IngestApplicantProfileAsync()
    {
        var entries = await DataLoader.LoadApplicantEntriesAsync(_settings.DataFilePath);
        if (entries.Count == 0)
        {
            _logger.LogWarning("No applicant entries found in source data.");
            return;
        }

        var chunks = DataLoader.ChunkEntries(entries);
        _logger.LogInformation("Loaded {EntryCount} entries and generated {ChunkCount} chunks.", entries.Count, chunks.Count);

        var chunkVectors = new List<(ApplicantChunk Chunk, float[] Vector)>();
        foreach (var chunk in chunks)
        {
            var vector = await _ollamaClient.EmbedAsync(chunk.Content);
            chunkVectors.Add((chunk, vector));
        }

        var vectorSize = chunkVectors[0].Vector.Length;
        await _qdrantClient.EnsureCollectionAsync(vectorSize);
        await _qdrantClient.UpsertAsync(chunkVectors);

        _logger.LogInformation("Ingestion complete. Upserted {ChunkCount} applicant chunks into collection {CollectionName}.", chunks.Count, _settings.CollectionName);
    }

    public async Task<string> MatchApplicantToJobAsync(string jobDescription)
    {
        var queryVector = await _ollamaClient.EmbedAsync(jobDescription);
        var hits = await _qdrantClient.SearchAsync(queryVector, _settings.TopK);

        var filtered = hits
            .Where(h => h.Score >= _settings.MinScore)
            .OrderByDescending(h => h.Score)
            .ToList();

        if (filtered.Count == 0)
        {
            return "No strong applicant evidence was found for this job description. Try ingesting data first or reducing MinScore.";
        }

        var averageScore = filtered.Average(h => h.Score);
        var scoreBand = ToScoreBand(averageScore);

        var prompt = BuildPrompt(jobDescription, filtered, scoreBand, averageScore);
        string llmResponse;
        try
        {
            llmResponse = await _ollamaClient.ChatAsync(prompt);
        }
        catch (Exception ex) when (ex is TaskCanceledException or TimeoutException or HttpRequestException)
        {
            _logger.LogWarning("Chat generation timed out or failed ({Reason}). Returning deterministic fallback analysis.", ex.Message);
            llmResponse = BuildFallbackAnalysis(filtered);
        }

        var citations = BuildCitations(filtered);

        var output = new StringBuilder();
        output.AppendLine($"Match Score: {scoreBand} ({averageScore:0.00})");
        output.AppendLine();
        output.AppendLine(llmResponse.Trim());
        output.AppendLine();
        output.AppendLine("Evidence Used:");
        output.Append(citations);

        return output.ToString();
    }

    private static string BuildFallbackAnalysis(IReadOnlyList<SearchHit> hits)
    {
        var topSkills = hits
            .Where(h => string.Equals(h.Chunk.Category, "skill", StringComparison.OrdinalIgnoreCase))
            .Take(3)
            .Select(h => $"- {h.Chunk.Title} [{h.Id}]")
            .ToArray();

        var topRoles = hits
            .Where(h => string.Equals(h.Chunk.Category, "role", StringComparison.OrdinalIgnoreCase))
            .Take(3)
            .Select(h => $"- {h.Chunk.Title} [{h.Id}]")
            .ToArray();

        var topResponsibilities = hits
            .Where(h => string.Equals(h.Chunk.Category, "responsibility", StringComparison.OrdinalIgnoreCase))
            .Take(3)
            .Select(h => $"- {h.Chunk.Title}: {h.Chunk.Content} [{h.Id}]")
            .ToArray();

        var sb = new StringBuilder();
        sb.AppendLine("Best-Fit Skills");
        sb.AppendLine(topSkills.Length > 0 ? string.Join(Environment.NewLine, topSkills) : "- No strong skill evidence identified.");
        sb.AppendLine();
        sb.AppendLine("Relevant Roles");
        sb.AppendLine(topRoles.Length > 0 ? string.Join(Environment.NewLine, topRoles) : "- No strong role evidence identified.");
        sb.AppendLine();
        sb.AppendLine("Responsibilities Evidence");
        sb.AppendLine(topResponsibilities.Length > 0 ? string.Join(Environment.NewLine, topResponsibilities) : "- No strong responsibility evidence identified.");
        sb.AppendLine();
        sb.AppendLine("Skill Gaps");
        sb.AppendLine("- Could not run LLM synthesis in time, so nuanced gap analysis is limited. Review missing domain/tooling keywords against required job criteria.");
        sb.AppendLine();
        sb.AppendLine("Recommendation");
        sb.AppendLine("- Use this evidence-backed shortlist as a baseline. Re-run when Ollama is responsive for richer narrative analysis.");

        return sb.ToString();
    }

    private static string BuildPrompt(string jobDescription, IReadOnlyList<SearchHit> hits, string scoreBand, double score)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Evaluate how well the applicant fits this job description.");
        sb.AppendLine("Use only the provided evidence context.");
        sb.AppendLine();
        sb.AppendLine("Return sections with these exact titles:");
        sb.AppendLine("1. Best-Fit Skills");
        sb.AppendLine("2. Relevant Roles");
        sb.AppendLine("3. Responsibilities Evidence");
        sb.AppendLine("4. Skill Gaps");
        sb.AppendLine("5. Recommendation");
        sb.AppendLine();
        sb.AppendLine($"Current retrieval score band: {scoreBand} ({score:0.00}).");
        sb.AppendLine();
        sb.AppendLine("Job Description:");
        sb.AppendLine(jobDescription);
        sb.AppendLine();
        sb.AppendLine("Applicant Evidence Context:");

        foreach (var hit in hits)
        {
            sb.AppendLine($"- [{hit.Id}] category={hit.Chunk.Category}; title={hit.Chunk.Title}; years={hit.Chunk.Years}; recencyYears={hit.Chunk.RecencyYears}; score={hit.Score:0.00}");
            sb.AppendLine($"  content={hit.Chunk.Content}");
            if (hit.Chunk.Tags.Length > 0)
            {
                sb.AppendLine($"  tags={string.Join(',', hit.Chunk.Tags)}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("In each section, cite evidence ids in square brackets, for example [profile-role-1-chunk-1].");
        sb.AppendLine("If evidence is weak, explicitly state uncertainty and avoid unsupported claims.");

        return sb.ToString();
    }

    private static string BuildCitations(IReadOnlyList<SearchHit> hits)
    {
        var sb = new StringBuilder();

        foreach (var hit in hits)
        {
            sb.AppendLine($"- [{hit.Id}] ({hit.Chunk.Category}, score={hit.Score:0.00}) {hit.Chunk.Title}");
        }

        return sb.ToString();
    }

    private static string ToScoreBand(double value)
    {
        return value switch
        {
            >= 0.75 => "Strong",
            >= 0.5 => "Moderate",
            _ => "Weak"
        };
    }
}
