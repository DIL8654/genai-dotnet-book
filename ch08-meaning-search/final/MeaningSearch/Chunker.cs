using System.Text.RegularExpressions;

namespace MeaningSearch;

/// <summary>Cuts an article into pieces at paragraph breaks. Chapter 9 adds smarter ways to cut.</summary>
public static class Chunker
{
    /// <summary>
    /// Split on blank lines, then join neighbouring paragraphs while the piece stays within <paramref name="maxChars"/>.
    /// A single paragraph longer than the limit is kept whole: we never cut in the middle of a paragraph.
    /// The title is the first "# " heading, or the source name if there is none.
    /// </summary>
    public static List<Chunk> Split(string source, string markdown, int maxChars)
    {
        string title = source;
        var paragraphs = new List<string>();
        foreach (string p in Regex.Split(markdown.Trim(), @"\n\s*\n"))
        {
            string para = p.Trim();
            if (para.Length == 0) continue;
            if (para.StartsWith("# ") && !para.Contains('\n'))
            {
                title = para[2..].Trim();
                continue;
            }
            paragraphs.Add(para);
        }

        var chunks = new List<Chunk>();
        var current = new System.Text.StringBuilder();
        foreach (string para in paragraphs)
        {
            if (current.Length > 0 && current.Length + 2 + para.Length > maxChars)
            {
                chunks.Add(new Chunk(source, chunks.Count, title, current.ToString()));
                current.Clear();
            }
            if (current.Length > 0) current.Append("\n\n");
            current.Append(para);
        }
        if (current.Length > 0) chunks.Add(new Chunk(source, chunks.Count, title, current.ToString()));
        return chunks;
    }
}
