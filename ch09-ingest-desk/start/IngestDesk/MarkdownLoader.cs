namespace IngestDesk;

/// <summary>
/// Reads Markdown. A section starts at each heading (# to ###) and runs to the next one.
/// The title of a section is its heading path, such as "Export your data and its limits > Timing".
/// An optional front matter block at the top ("---", lines like "product: cloud", "---") sets the product.
/// </summary>
public static class MarkdownLoader
{
    public const string DefaultProduct = "general";

    public static List<Section> Sections(string source, string markdown)
    {
        string text = markdown.Replace("\r\n", "\n");
        var meta = new Dictionary<string, string>();
        if (text.StartsWith("---\n", StringComparison.Ordinal))
        {
            int end = text.IndexOf("\n---", 4, StringComparison.Ordinal);
            if (end > 0)
            {
                foreach (string line in text[4..end].Split('\n'))
                {
                    int colon = line.IndexOf(':');
                    if (colon > 0) meta[line[..colon].Trim()] = line[(colon + 1)..].Trim();
                }
                int after = text.IndexOf('\n', end + 1);
                text = after < 0 ? "" : text[(after + 1)..];
            }
        }
        string product = meta.GetValueOrDefault("product", DefaultProduct);

        var result = new List<Section>();
        var path = new string?[3];
        var body = new System.Text.StringBuilder();
        bool inCode = false;
        foreach (string line in text.Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal)) inCode = !inCode;
            int level = inCode ? 0 : HeadingLevel(line);
            if (level > 0)
            {
                Flush(result, source, path, body, product);
                path[level - 1] = line[(level + 1)..].Trim();
                for (int i = level; i < path.Length; i++) path[i] = null;
            }
            else
            {
                body.Append(line).Append('\n');
            }
        }
        Flush(result, source, path, body, product);
        return result;
    }

    /// <summary>1 to 3 for "# ", "## ", "### "; 0 for any other line.</summary>
    internal static int HeadingLevel(string line)
    {
        for (int level = 1; level <= 3; level++)
            if (line.StartsWith(new string('#', level) + " ", StringComparison.Ordinal)) return level;
        return 0;
    }

    private static void Flush(List<Section> result, string source, string?[] path, System.Text.StringBuilder body, string product)
    {
        string text = body.ToString().Trim();
        body.Clear();
        if (text.Length == 0) return;
        List<string> parts = path.Where(p => p is not null).Select(p => p!).ToList();
        result.Add(new Section(parts.Count == 0 ? source : string.Join(" > ", parts), text, product));
    }
}
