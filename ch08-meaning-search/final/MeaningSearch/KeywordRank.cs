using System.Text.RegularExpressions;

namespace MeaningSearch;

/// <summary>Chapter 7's word-counting ranking, kept here so you can compare it with meaning search side by side.</summary>
public static class KeywordRank
{
    private static readonly HashSet<string> Skip =
    [
        "the", "and", "for", "how", "can", "you", "are", "our", "not", "but", "has", "was", "did", "why", "who", "its",
        "any", "all", "one", "out", "get", "use", "that", "this", "with", "have", "from", "what", "does", "your", "when",
        "will", "there", "about", "into", "they", "them", "then",
    ];

    /// <summary>The pieces that share at least one word with the question, best first. The score is the number of matching words.</summary>
    public static List<Hit> Rank(string question, IEnumerable<Chunk> chunks, int k)
    {
        HashSet<string> wanted = [.. Words(question)];
        return chunks
            .Select(c => new Hit(c, Words(c.EmbeddingInput).Count(w => wanted.Contains(w))))
            .Where(h => h.Score > 0)
            .OrderByDescending(h => h.Score).ThenBy(h => h.Chunk.Source, StringComparer.Ordinal).ThenBy(h => h.Chunk.Index)
            .Take(k)
            .ToList();
    }

    internal static List<string> Words(string text) =>
        Regex.Split(text.ToLowerInvariant(), "[^a-z0-9]+").Where(w => w.Length >= 3 && !Skip.Contains(w)).ToList();
}
