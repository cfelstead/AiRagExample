namespace RagDemo;

public static class TextChunker
{
    public static IReadOnlyList<string> ChunkBySentences(string text, int maxChars = 420)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var sentences = text
            .Split(['.', '!', '?'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToArray();

        if (sentences.Length == 0)
        {
            return [text.Trim()];
        }

        var chunks = new List<string>();
        var buffer = new List<string>();
        var currentLength = 0;

        foreach (var sentence in sentences)
        {
            var candidate = sentence.Trim();
            var extraLength = candidate.Length + (buffer.Count > 0 ? 2 : 0);

            if (currentLength + extraLength > maxChars && buffer.Count > 0)
            {
                chunks.Add(string.Join(". ", buffer) + ".");
                buffer.Clear();
                currentLength = 0;
            }

            buffer.Add(candidate);
            currentLength += extraLength;
        }

        if (buffer.Count > 0)
        {
            chunks.Add(string.Join(". ", buffer) + ".");
        }

        return chunks;
    }
}
