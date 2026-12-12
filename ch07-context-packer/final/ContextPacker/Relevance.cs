using System.Text.RegularExpressions;

namespace PromptPacker;

/// <summary>
/// A deliberately simple ranking: count how often the question's words appear in a document.
/// Chapter 8 replaces it with embeddings. The packer does not care which one you use.
/// </summary>
public static class Relevance
{
    private static readonly HashSet<string> Skip =
    [
        "the", "and", "for", "how", "can", "you", "are", "our", "not", "but", "has", "was",
        "did", "why", "who", "its", "any", "all", "one", "out", "get", "use", "that", "this", "with", "have",
        "from", "what", "does", "your", "when", "will", "there", "about", "into", "they", "them", "then",
        "should", "would", "could",
    ];

    /// <summary>Documents that share at least one word with the question, best first. Ties go in name order.</summary>
    public static List<Doc> Rank(string question, IEnumerable<Doc> docs)
    {
        HashSet<string> wanted = [.. Split(question)];
        return docs
            .Select(d => (Doc: d, Score: Split(d.Name + " " + d.Text).Count(w => wanted.Contains(w))))
            .Where(s => s.Score > 0)
            .OrderByDescending(s => s.Score).ThenBy(s => s.Doc.Name, StringComparer.Ordinal)
            .Select(s => s.Doc)
            .ToList();
    }

    /// <summary>Every usable word in the text, in order, repeats included: lower case, at least three letters, not filler.</summary>
    internal static List<string> Split(string text) =>
        Regex.Split(text.ToLowerInvariant(), "[^a-z0-9]+").Where(w => w.Length >= 3 && !Skip.Contains(w)).ToList();
}
