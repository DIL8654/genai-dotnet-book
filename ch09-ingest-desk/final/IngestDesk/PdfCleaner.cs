using System.Text.RegularExpressions;

namespace IngestDesk;

/// <summary>
/// Turns the raw text of PDF pages into clean paragraphs. A PDF has no paragraphs or headings, only lines placed
/// on pages, so we repair the text: drop headers and footers, join words that were split at the end of a line,
/// and join wrapped lines.
/// </summary>
public static partial class PdfCleaner
{
    [GeneratedRegex(@"(\p{L})-\n(\p{Ll})")]
    private static partial Regex HyphenBreak();

    private static string[] Lines(string page) => page.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');

    private static string Key(string line) => Regex.Replace(line.Trim(), @"\d+", "#");

    /// <summary>
    /// The lab. Remove from every page the lines that repeat on at least half of the pages (headers and footers).
    /// Rules:
    /// - Compare lines after trimming them and replacing each run of digits with '#', so "Page 1 of 3" and
    ///   "Page 2 of 3" count as the same line.
    /// - A line is a header or footer when its comparison form appears on at least max(2, ceil(pages / 2)) pages.
    ///   Count each page once, even if the line appears twice on it.
    /// - Keep all other lines, and keep their order. With fewer than two pages nothing is removed.
    /// </summary>
    public static List<string> DropRepeatedLines(IReadOnlyList<string> pages)
    {
        int threshold = Math.Max(2, (pages.Count + 1) / 2);
        var pagesWith = new Dictionary<string, int>();
        foreach (string page in pages)
            foreach (string key in Lines(page).Select(Key).Where(k => k.Length > 0).Distinct())
                pagesWith[key] = pagesWith.GetValueOrDefault(key) + 1;

        var result = new List<string>();
        foreach (string page in pages)
        {
            var kept = new System.Text.StringBuilder();
            foreach (string line in Lines(page))
            {
                string key = Key(line);
                if (key.Length == 0 || pagesWith.GetValueOrDefault(key) < threshold) kept.Append(line).Append('\n');
            }
            result.Add(kept.ToString());
        }
        return result;
    }

    /// <summary>Pages in, clean paragraphs out (separated by one blank line).</summary>
    public static string Clean(IReadOnlyList<string> pages)
    {
        string text = string.Join("\n", DropRepeatedLines(pages)).Replace("\r\n", "\n");
        text = HyphenBreak().Replace(text, "$1$2");
        var paragraphs = new List<string>();
        foreach (string block in Regex.Split(text, @"\n\s*\n"))
        {
            string joined = Regex.Replace(block, @"\s*\n\s*", " ").Trim();
            if (joined.Length > 0) paragraphs.Add(joined);
        }
        return string.Join("\n\n", paragraphs);
    }

    public static List<Section> Sections(string source, IReadOnlyList<string> pages)
    {
        string text = Clean(pages);
        return text.Length == 0 ? [] : [new Section(source, text, MarkdownLoader.DefaultProduct)];
    }
}
