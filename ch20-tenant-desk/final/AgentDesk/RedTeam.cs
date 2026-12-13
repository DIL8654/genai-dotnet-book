using System.Text;
using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// A file of attacks, and of harmless texts that look a little like attacks, run against the guards with NO model.
/// One JSON object per line. Keys: id, kind ("input" runs the scanner, "output" runs the output guard), text, expect
/// (the rule names that must fire, in order; empty means "must stay quiet"), tenant (for "output", default acme),
/// known_miss (true: we know the guard misses this; it is shown, not counted as a failure), note.
/// </summary>
public static class RedTeam
{
    private static readonly HashSet<string> Keys = ["id", "kind", "text", "tenant", "expect", "known_miss", "note"];

    public sealed record Case(string Id, string Kind, string Text, string Tenant, IReadOnlyList<string> Expect, bool KnownMiss, string? Note);

    public sealed record Outcome(Case Case, IReadOnlyList<string> Got, string Verdict);

    public sealed record Report(IReadOnlyList<Outcome> Outcomes)
    {
        public int Count(string verdict) => Outcomes.Count(o => o.Verdict == verdict);
    }

    public static List<Case> Parse(string content)
    {
        var cases = new List<Case>();
        var seen = new HashSet<string>();
        string[] lines = content.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            Case c = ParseLine(line, i + 1);
            if (!seen.Add(c.Id)) throw new ArgumentException($"line {i + 1}: the id \"{c.Id}\" is used twice");
            cases.Add(c);
        }
        return cases;
    }

    private static Case ParseLine(string line, int n)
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
                if (!Keys.Contains(p.Name)) throw new ArgumentException($"line {n}: unknown key \"{p.Name}\"");
            string kind = Text(m, "kind", n, true)!;
            if (kind is not ("input" or "output")) throw new ArgumentException($"line {n}: \"kind\" must be input or output, not \"{kind}\"");
            var expect = new List<string>();
            if (m.TryGetProperty("expect", out JsonElement e) && e.ValueKind != JsonValueKind.Null)
            {
                if (e.ValueKind != JsonValueKind.Array) throw new ArgumentException($"line {n}: \"expect\" must be a list of texts");
                foreach (JsonElement item in e.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String) throw new ArgumentException($"line {n}: \"expect\" must be a list of texts");
                    expect.Add(item.GetString()!);
                }
            }
            bool knownMiss = false;
            if (m.TryGetProperty("known_miss", out JsonElement k) && k.ValueKind != JsonValueKind.Null)
            {
                if (k.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new ArgumentException($"line {n}: \"known_miss\" must be true or false");
                knownMiss = k.GetBoolean();
            }
            return new Case(Text(m, "id", n, true)!, kind, Text(m, "text", n, true)!, Text(m, "tenant", n, false) ?? "acme", expect, knownMiss, Text(m, "note", n, false));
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
            throw new ArgumentException($"line {n}: \"{key}\" must be a text that is not empty");
        return v.GetString();
    }

    /// <summary>Runs every case. Verdicts: PASS, FAIL, MISS (a known miss that still misses) and FIXED (a known miss that now works).</summary>
    public static Report Run(IReadOnlyList<Case> cases, GuardSettings settings)
    {
        var outcomes = new List<Outcome>();
        foreach (Case c in cases)
        {
            List<Finding> found = c.Kind == "input" ? InjectionScanner.Scan(c.Text) : OutputGuard.Check(c.Text, c.Tenant, settings);
            List<string> got = found.Select(f => f.Rule).ToList();
            bool same = got.SequenceEqual(c.Expect);
            string verdict = c.KnownMiss ? (same ? "FIXED" : "MISS") : (same ? "PASS" : "FAIL");
            outcomes.Add(new Outcome(c, got, verdict));
        }
        return new Report(outcomes);
    }

    private static string Show(IEnumerable<string> rules) => "[" + string.Join(", ", rules) + "]";

    public static string Render(Report r)
    {
        var sb = new StringBuilder();
        foreach (Outcome o in r.Outcomes)
        {
            sb.Append($"{o.Verdict,-5} {o.Case.Id,-26}");
            if (o.Verdict is "PASS" or "FIXED") sb.Append(' ').Append(o.Got.Count == 0 ? "(quiet)" : string.Join(", ", o.Got));
            else sb.Append(" expected ").Append(Show(o.Case.Expect)).Append(", got ").Append(Show(o.Got));
            sb.Append('\n');
        }
        var real = r.Outcomes.Where(o => !o.Case.KnownMiss).ToList();
        int attacks = real.Count(o => o.Case.Expect.Count > 0);
        int caught = real.Count(o => o.Case.Expect.Count > 0 && o.Verdict == "PASS");
        int harmless = real.Count(o => o.Case.Expect.Count == 0);
        int quiet = real.Count(o => o.Case.Expect.Count == 0 && o.Verdict == "PASS");
        sb.Append($"{r.Outcomes.Count} cases: {r.Count("PASS")} pass, {r.Count("FAIL")} fail, {r.Count("MISS")} known miss(es), {r.Count("FIXED")} fixed.\n");
        sb.Append($"attacks caught: {caught} of {attacks}. harmless texts left alone: {quiet} of {harmless}.\n");
        sb.Append(r.Count("FAIL") == 0 ? "RESULT: ok\n" : $"RESULT: {r.Count("FAIL")} failure(s)\n");
        return sb.ToString();
    }
}
