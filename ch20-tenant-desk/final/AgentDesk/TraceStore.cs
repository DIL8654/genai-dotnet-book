using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AgentDesk;

/// <summary>Traces on disk: one JSON object per line, appended as runs end. A file you can read, grep and copy.</summary>
public static class TraceStore
{
    /// <summary>Real runs.</summary>
    public const string Traces = "traces.jsonl";

    /// <summary>Runs of the evaluation set, kept apart so that they never count as real traffic.</summary>
    public const string EvalTraces = "eval-traces.jsonl";

    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static void Append(string file, Trace t)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            File.AppendAllText(file, ToJson(t) + "\n");
        }
        catch (IOException e)
        {
            // A trace that cannot be written must never break the run it describes.
            Console.Error.WriteLine($"warning: could not write the trace to {file} ({e.Message})");
        }
    }

    /// <summary>Every trace in the file, oldest first. A file that does not exist has no traces.</summary>
    public static List<Trace> ReadAll(string file)
    {
        var all = new List<Trace>();
        if (!File.Exists(file)) return all;
        int n = 0;
        foreach (string line in File.ReadLines(file))
        {
            n++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                all.Add(FromJson(line));
            }
            catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException or FormatException)
            {
                throw new ArgumentException($"{Path.GetFileName(file)}, line {n}: {e.Message}");
            }
        }
        return all;
    }

    /// <summary>
    /// "last" is the newest trace. Otherwise the id, or a start of an id (then the newest trace that starts with it).
    /// A wrong name is one clear message that lists the newest ids.
    /// </summary>
    public static Trace Find(IReadOnlyList<Trace> traces, string name)
    {
        if (traces.Count == 0) throw new ArgumentException("there are no traces yet: run the team once first");
        if (name == "last") return traces[^1];
        Trace? found = null;
        foreach (Trace t in traces)
        {
            if (t.Id == name) return t;
            if (t.Id.StartsWith(name, StringComparison.Ordinal)) found = t;
        }
        if (found is null)
        {
            string ids = string.Join(", ", traces.Skip(Math.Max(0, traces.Count - 5)).Select(t => t.Id));
            throw new ArgumentException($"no trace with id {name}. The newest ids: {ids}");
        }
        return found;
    }

    public static string ToJson(Trace t)
    {
        var sb = new StringBuilder();
        sb.Append($"{{\"id\":{Q(t.Id)},\"tenant\":{Q(t.Tenant)},\"question\":{Q(t.Question)},\"route\":{Q(t.Route)},\"status\":{Q(t.Status)}");
        sb.Append($",\"start\":{t.StartMs},\"end\":{t.EndMs},\"spans\":[");
        for (int i = 0; i < t.Spans.Count; i++)
        {
            Span s = t.Spans[i];
            if (i > 0) sb.Append(',');
            sb.Append($"{{\"id\":{s.Id},\"parent\":{s.Parent},\"kind\":{Q(s.Kind)},\"name\":{Q(s.Name)},\"start\":{s.StartMs},\"end\":{s.EndMs},\"status\":{Q(s.Status)},\"attrs\":{{");
            sb.Append(string.Join(",", s.Attrs.Select(kv => Q(kv.Key) + ":" + Q(kv.Value))));
            sb.Append("}}");
        }
        return sb.Append("]}").ToString();
    }

    public static Trace FromJson(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement top = doc.RootElement;
        if (top.ValueKind != JsonValueKind.Object || !top.TryGetProperty("spans", out JsonElement items) || items.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("this is not a trace");
        var spans = new List<Span>();
        foreach (JsonElement m in items.EnumerateArray())
        {
            var attrs = new Dictionary<string, string>();
            if (m.TryGetProperty("attrs", out JsonElement a) && a.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty p in a.EnumerateObject()) attrs[p.Name] = p.Value.ToString();
            }
            spans.Add(new Span((int)Num(m, "id"), (int)Num(m, "parent"), Str(m, "kind"), Str(m, "name"), Num(m, "start"), Num(m, "end"),
                Str(m, "status"), attrs));
        }
        return new Trace(Str(top, "id"), Str(top, "tenant"), Str(top, "question"), Str(top, "route"), Str(top, "status"),
            Num(top, "start"), Num(top, "end"), spans);
    }

    private static string Str(JsonElement e, string key) => e.TryGetProperty(key, out JsonElement v) ? v.ToString() : "";

    private static long Num(JsonElement e, string key) =>
        e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;

    private static string Q(string s) => JsonSerializer.Serialize(s, Plain);
}
