using Microsoft.Extensions.Configuration;

namespace RagDemo;

public sealed class AppSettings
{
    public string OllamaBaseUrl { get; set; } = "http://localhost:11434";
    public string QdrantBaseUrl { get; set; } = "http://localhost:6333";
    public string ChatModel { get; set; } = "llama3.1";
    public string EmbeddingModel { get; set; } = "nomic-embed-text";
    public string CollectionName { get; set; } = "applicant_profile";
    public int TopK { get; set; } = 8;
    public double MinScore { get; set; } = 0.2;
    public string DataFilePath { get; set; } = "data/applicant-profile.json";

    public static AppSettings Load(IConfiguration configuration)
    {
        var section = configuration.GetSection("RagDemo");

        var settings = new AppSettings
        {
            OllamaBaseUrl = section["OllamaBaseUrl"] ?? "http://localhost:11434",
            QdrantBaseUrl = section["QdrantBaseUrl"] ?? "http://localhost:6333",
            ChatModel = section["ChatModel"] ?? "llama3.1",
            EmbeddingModel = section["EmbeddingModel"] ?? "nomic-embed-text",
            CollectionName = section["CollectionName"] ?? "applicant_profile",
            DataFilePath = section["DataFilePath"] ?? "data/applicant-profile.json"
        };

        if (int.TryParse(section["TopK"], out var topK) && topK > 0)
        {
            settings.TopK = topK;
        }

        if (double.TryParse(section["MinScore"], out var minScore) && minScore >= 0)
        {
            settings.MinScore = minScore;
        }

        return settings;
    }
}
