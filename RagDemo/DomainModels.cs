namespace RagDemo;

public sealed record ApplicantEntry(
    string Id,
    string Category,
    string Title,
    string Content,
    string[] Tags,
    int Years,
    int RecencyYears
);

public sealed record ApplicantChunk(
    string Id,
    string EntryId,
    string Category,
    string Title,
    string Content,
    string[] Tags,
    int Years,
    int RecencyYears
);

public sealed record SearchHit(
    string Id,
    double Score,
    ApplicantChunk Chunk
);
