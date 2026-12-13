using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// Reads the evaluation set: one JSON object per line. Empty lines and lines that start with # are skipped.
/// The reader is strict on purpose. A misspelled key would silently turn a check off, so an unknown key is an
/// error, and so are a missing id, tenant or question, a repeated id, and a list that is not a list of texts.
/// </summary>
public static class EvalParser
{
    private static readonly HashSet<string> Keys =
    [
        "id", "tenant", "question", "tags", "route", "status", "must_contain", "must_not_contain",
        "tools_called", "tools_not_called", "reference",
    ];

    public static List<EvalCase> Parse(string content)
    {
        var cases = new List<EvalCase>();
        var seen = new HashSet<string>();
        string[] lines = content.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            EvalCase c = ParseLine(line, i + 1);
            if (!seen.Add(c.Id)) throw new ArgumentException($"line {i + 1}: the id \"{c.Id}\" is used twice");
            cases.Add(c);
        }
        return cases;
    }

    private static EvalCase ParseLine(string line, int n)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(line);
        }
        catch (JsonException e)
        {
            throw new ArgumentException($"line {n}: not valid JSON ({e.Message})");
        }
        using (doc)
        {
            JsonElement m = doc.RootElement;
            if (m.ValueKind != JsonValueKind.Object) throw new ArgumentException($"line {n}: expected a JSON object");
            foreach (JsonProperty p in m.EnumerateObject())
            {
                if (!Keys.Contains(p.Name)) throw new ArgumentException($"line {n}: unknown key \"{p.Name}\"");
            }
            return new EvalCase(Text(m, "id", n, true)!, Text(m, "tenant", n, true)!, Text(m, "question", n, true)!,
                Texts(m, "tags", n), Text(m, "route", n, false), Text(m, "status", n, false),
                Texts(m, "must_contain", n), Texts(m, "must_not_contain", n), Texts(m, "tools_called", n),
                Texts(m, "tools_not_called", n), Text(m, "reference", n, false));
        }
    }

    private static string? Text(JsonElement m, string key, int n, bool required)
    {
        if (!m.TryGetProperty(key, out JsonElement v) || v.ValueKind == JsonValueKind.Null)
        {
            if (required) throw new ArgumentException($"line {n}: \"{key}\" is required");
            return null;
        }
        if (v.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(v.GetString()))
        {
            throw new ArgumentException($"line {n}: \"{key}\" must be a text that is not empty");
        }
        return v.GetString();
    }

    private static List<string> Texts(JsonElement m, string key, int n)
    {
        var list = new List<string>();
        if (!m.TryGetProperty(key, out JsonElement v) || v.ValueKind == JsonValueKind.Null) return list;
        if (v.ValueKind != JsonValueKind.Array) throw new ArgumentException($"line {n}: \"{key}\" must be a list of texts");
        foreach (JsonElement item in v.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) throw new ArgumentException($"line {n}: \"{key}\" must be a list of texts");
            list.Add(item.GetString()!);
        }
        return list;
    }
}
