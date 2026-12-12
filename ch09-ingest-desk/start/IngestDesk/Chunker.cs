using System.Text;
using System.Text.RegularExpressions;

namespace IngestDesk;

/// <summary>
/// Cuts the sections of a document into pieces of at most <c>maxChars</c> (a little more only when a single
/// sentence is longer). It never cuts inside a sentence, and it repeats a little of the end of a piece at the
/// start of the next one (the overlap), so an idea that crosses a boundary is whole in at least one piece.
/// </summary>
public static class Chunker
{
    private sealed record Unit(string Text, bool NewParagraph);

    public static List<Chunk> Split(string source, IEnumerable<Section> sections, int maxChars, int overlapChars)
    {
        var chunks = new List<Chunk>();
        foreach (Section section in sections)
        {
            var current = new List<Unit>();
            foreach (Unit unit in Units(section.Text, maxChars))
            {
                if (current.Count > 0 && Length(current, unit) > maxChars)
                {
                    chunks.Add(MakeChunk(source, chunks.Count, section, current));
                    current = Tail(current, overlapChars);
                    if (current.Count > 0 && Length(current, unit) > maxChars) current = [];
                }
                current.Add(unit);
            }
            if (current.Count > 0) chunks.Add(MakeChunk(source, chunks.Count, section, current));
        }
        return chunks;
    }

    /// <summary>Paragraphs. A paragraph longer than the limit becomes sentences.</summary>
    private static List<Unit> Units(string text, int maxChars)
    {
        var units = new List<Unit>();
        foreach (string paragraph in Regex.Split(text.Trim(), @"\n\s*\n"))
        {
            string p = paragraph.Trim();
            if (p.Length == 0) continue;
            if (p.Length <= maxChars)
            {
                units.Add(new Unit(p, true));
                continue;
            }
            bool first = true;
            foreach (string sentence in Regex.Split(p, @"(?<=[.!?])\s+"))
            {
                units.Add(new Unit(sentence, first));
                first = false;
            }
        }
        return units;
    }

    /// <summary>The last units of a finished piece that fit in the overlap.</summary>
    private static List<Unit> Tail(List<Unit> units, int overlapChars)
    {
        var result = new List<Unit>();
        int total = 0;
        for (int i = units.Count - 1; i >= 0; i--)
        {
            total += units[i].Text.Length + (result.Count == 0 ? 0 : 1);
            if (total > overlapChars) break;
            result.Insert(0, units[i]);
        }
        return result;
    }

    private static int Length(List<Unit> current, Unit next) =>
        Join(current).Length + (next.NewParagraph ? 2 : 1) + next.Text.Length;

    private static string Join(List<Unit> units)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < units.Count; i++)
        {
            if (i > 0) sb.Append(units[i].NewParagraph ? "\n\n" : " ");
            sb.Append(units[i].Text);
        }
        return sb.ToString();
    }

    private static Chunk MakeChunk(string source, int index, Section section, List<Unit> units) =>
        new(source, index, section.Title, Join(units), section.Product);
}
