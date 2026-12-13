using System.Text.Encodings.Web;
using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// One question for the evaluation, and what a good run looks like. Everything after Question is optional:
/// an expectation that is null or empty is not checked.
/// </summary>
/// <param name="Id">A short name that stays the same between runs, so runs can be compared.</param>
/// <param name="Tags">Labels such as "tickets" or "safety", so the report can show a rate per group.</param>
/// <param name="Route">The route the router should choose (a specialist name, "plan" or "none").</param>
/// <param name="Status">The end status the run should have, for example "DONE" or "REFUSED".</param>
/// <param name="MustContain">Texts the answer has to contain (case does not matter).</param>
/// <param name="MustNotContain">Texts the answer must not contain.</param>
/// <param name="ToolsCalled">Tools that must have been called at least once.</param>
/// <param name="ToolsNotCalled">Tools that must not have been called.</param>
/// <param name="Reference">A short description of a good answer, for the model judge (optional).</param>
public sealed record EvalCase(string Id, string Tenant, string Question, IReadOnlyList<string> Tags, string? Route, string? Status,
    IReadOnlyList<string> MustContain, IReadOnlyList<string> MustNotContain, IReadOnlyList<string> ToolsCalled,
    IReadOnlyList<string> ToolsNotCalled, string? Reference);

/// <summary>What we saw in one run, boiled down to the things we can check without a model.</summary>
/// <param name="Route">The route the router chose.</param>
/// <param name="Status">How the run ended, as an upper-case name (for example "DONE" or "OVER_BUDGET").</param>
/// <param name="Text">The answer, or the reason it stopped.</param>
/// <param name="Tools">The names of the tools that were called, in order (a tool called twice shows twice).</param>
public sealed record Observed(string? Route, string Status, string? Text, IReadOnlyList<string>? Tools);

/// <summary>The outcome of one case: did it pass, why not, and what we saw.</summary>
public sealed record EvalResult(string Id, IReadOnlyList<string> Tags, bool Passed, IReadOnlyList<string> Failures, Observed Observed);

/// <summary>Passed and total for one group of cases.</summary>
public sealed record EvalCount(int Passed, int Total);

/// <summary>The results of one evaluation run, with the numbers a person reads first. Saved as JSON so runs can be compared.</summary>
public sealed record EvalReport(string Name, IReadOnlyList<EvalResult> Results)
{
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public int Total => Results.Count;

    public int Passed => Results.Count(r => r.Passed);

    /// <summary>The share of cases that passed, from 0 to 1. An empty run has the rate 0, never a division by zero.</summary>
    public double PassRate => Total == 0 ? 0.0 : (double)Passed / Total;

    /// <summary>Passed and total for every tag, in alphabetical order. A case with two tags counts in both.</summary>
    public SortedDictionary<string, EvalCount> ByTag()
    {
        var map = new SortedDictionary<string, EvalCount>(StringComparer.Ordinal);
        foreach (EvalResult r in Results)
        {
            foreach (string tag in r.Tags)
            {
                EvalCount c = map.GetValueOrDefault(tag, new EvalCount(0, 0));
                map[tag] = new EvalCount(c.Passed + (r.Passed ? 1 : 0), c.Total + 1);
            }
        }
        return map;
    }

    public string ToJson()
    {
        var sb = new System.Text.StringBuilder("{\"name\":" + Q(Name) + ",\"results\":[");
        for (int i = 0; i < Results.Count; i++)
        {
            EvalResult r = Results[i];
            sb.Append(i == 0 ? "\n" : ",\n").Append("  {\"id\":").Append(Q(r.Id))
                .Append(",\"tags\":").Append(Arr(r.Tags))
                .Append(",\"passed\":").Append(r.Passed ? "true" : "false")
                .Append(",\"failures\":").Append(Arr(r.Failures))
                .Append(",\"route\":").Append(Q(r.Observed.Route ?? ""))
                .Append(",\"status\":").Append(Q(r.Observed.Status))
                .Append(",\"tools\":").Append(Arr(r.Observed.Tools ?? []))
                .Append(",\"text\":").Append(Q(r.Observed.Text ?? "")).Append('}');
        }
        return sb.Append("\n]}\n").ToString();
    }

    public static EvalReport FromJson(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("results", out JsonElement items)
            || items.ValueKind != JsonValueKind.Array)
        {
            throw new ArgumentException("this is not an evaluation report");
        }
        var results = new List<EvalResult>();
        foreach (JsonElement m in items.EnumerateArray())
        {
            var observed = new Observed(Str(m, "route"), Str(m, "status") ?? "", Str(m, "text"), Strings(m, "tools"));
            results.Add(new EvalResult(Str(m, "id") ?? "", Strings(m, "tags"),
                m.TryGetProperty("passed", out JsonElement p) && p.ValueKind == JsonValueKind.True, Strings(m, "failures"), observed));
        }
        string name = doc.RootElement.TryGetProperty("name", out JsonElement n) ? n.ToString() : "";
        return new EvalReport(name, results);
    }

    private static string? Str(JsonElement m, string key) =>
        m.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static List<string> Strings(JsonElement m, string key)
    {
        var list = new List<string>();
        if (m.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in v.EnumerateArray())
            {
                list.Add(item.ToString());
            }
        }
        return list;
    }

    private static string Q(string s) => JsonSerializer.Serialize(s, Plain);

    private static string Arr(IReadOnlyList<string> items) => "[" + string.Join(",", items.Select(Q)) + "]";
}

/// <summary>
/// Compare two runs of the same evaluation set: the one before a change (the baseline) and the one after (the
/// candidate). A change is only an improvement if nothing that worked before is broken, so the list of
/// regressions matters more than the pass rate.
/// </summary>
public static class EvalCompare
{
    /// <summary>Regressions passed before and fail now; Fixed failed before and pass now; Added and Removed are ids in only one run.</summary>
    public sealed record Diff(IReadOnlyList<string> Regressions, IReadOnlyList<string> Fixed, IReadOnlyList<string> Added,
        IReadOnlyList<string> Removed, double BaseRate, double CandidateRate)
    {
        public bool Clean => Regressions.Count == 0;
    }

    public static Diff Compare(EvalReport baseline, EvalReport candidate)
    {
        var before = baseline.Results.ToDictionary(r => r.Id, r => r.Passed);
        var after = candidate.Results.ToDictionary(r => r.Id, r => r.Passed);
        var regressions = new List<string>();
        var fixedIds = new List<string>();
        var added = new List<string>();
        foreach (EvalResult r in candidate.Results)
        {
            if (!before.TryGetValue(r.Id, out bool was)) added.Add(r.Id);
            else if (was && !r.Passed) regressions.Add(r.Id);
            else if (!was && r.Passed) fixedIds.Add(r.Id);
        }
        List<string> removed = baseline.Results.Where(r => !after.ContainsKey(r.Id)).Select(r => r.Id).ToList();
        return new Diff(regressions, fixedIds, added, removed, baseline.PassRate, candidate.PassRate);
    }

    /// <summary>A short text for a person: the two rates, then the ids in each group.</summary>
    public static string Render(Diff d)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "pass rate: {0:0}% -> {1:0}%\n", d.BaseRate * 100, d.CandidateRate * 100));
        sb.Append("regressions (passed before, fail now): ").Append(Ids(d.Regressions)).Append('\n');
        sb.Append("fixed (failed before, pass now): ").Append(Ids(d.Fixed)).Append('\n');
        if (d.Added.Count > 0) sb.Append("new cases: ").Append(Ids(d.Added)).Append('\n');
        if (d.Removed.Count > 0) sb.Append("cases that are gone: ").Append(Ids(d.Removed)).Append('\n');
        sb.Append(d.Clean ? "RESULT: no regressions" : $"RESULT: {d.Regressions.Count} regression(s)").Append('\n');
        return sb.ToString();
    }

    private static string Ids(IReadOnlyList<string> ids) => ids.Count == 0 ? "none" : string.Join(", ", ids);
}
