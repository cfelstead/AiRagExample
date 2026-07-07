using System.Text.Json;

namespace RagDemo;

public static class DataLoader
{
    public static async Task<IReadOnlyList<ApplicantEntry>> LoadApplicantEntriesAsync(string dataFilePath)
    {
        var resolvedPath = ResolvePath(dataFilePath);

        if (!File.Exists(resolvedPath))
        {
            throw new FileNotFoundException($"Applicant data file not found: {resolvedPath}");
        }

        await using var stream = File.OpenRead(resolvedPath);
        var entries = await JsonSerializer.DeserializeAsync<List<ApplicantEntry>>(stream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return entries ?? [];
    }

    public static IReadOnlyList<ApplicantChunk> ChunkEntries(IReadOnlyList<ApplicantEntry> entries)
    {
        var result = new List<ApplicantChunk>();

        foreach (var entry in entries)
        {
            var chunks = TextChunker.ChunkBySentences(entry.Content);
            if (chunks.Count == 0)
            {
                continue;
            }

            for (var i = 0; i < chunks.Count; i++)
            {
                var chunkId = $"{entry.Id}-chunk-{i + 1}";
                result.Add(new ApplicantChunk(
                    Id: chunkId,
                    EntryId: entry.Id,
                    Category: entry.Category,
                    Title: entry.Title,
                    Content: chunks[i],
                    Tags: entry.Tags,
                    Years: entry.Years,
                    RecencyYears: entry.RecencyYears));
            }
        }

        return result;
    }

    private static string ResolvePath(string path)
    {
        if (Path.IsPathRooted(path))
        {
            return path;
        }

        var currentDirectoryPath = Path.GetFullPath(path, Directory.GetCurrentDirectory());
        if (File.Exists(currentDirectoryPath))
        {
            return currentDirectoryPath;
        }

        return Path.GetFullPath(path, AppContext.BaseDirectory);
    }
}
