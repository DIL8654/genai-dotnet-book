using System.Text;

namespace AgentDesk;

/// <summary>A trace as text: a header, then every span, indented under the span it ran inside, with its time.</summary>
public static class TraceRender
{
    public static string Render(Trace t)
    {
        var sb = new StringBuilder();
        sb.Append(FormattableString.Invariant($"trace {t.Id}  {t.Tenant}  {t.Status}  route={(t.Route.Length == 0 ? "-" : t.Route)}  {t.Millis} ms\n"));
        sb.Append(FormattableString.Invariant($"  model calls {t.ModelCalls} ({t.FailedModelCalls} failed)  tokens in {t.TokensIn}, out {t.TokensOut} (estimated)  tool calls {t.ToolCalls}\n"));
        sb.Append("  question: ").Append(t.Question).Append('\n');
        var depth = new Dictionary<int, int>();
        foreach (Span s in t.Spans)
        {
            int d = s.Parent < 0 ? 0 : (depth.TryGetValue(s.Parent, out int p) ? p : 0) + 1;
            depth[s.Id] = d;
            string label = new string(' ', 2 * (d + 1)) + s.Kind;
            string line = FormattableString.Invariant($"{label,-11} {s.Name,-16} {s.Millis,6} ms  {s.Status,-5} {Detail(s)}");
            sb.Append(line.TrimEnd()).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>One line, for the oldest-first list of runs: id, tenant, status, time and counts.</summary>
    public static string Summary(Trace t) =>
        FormattableString.Invariant($"{t.Id,-28} {t.Tenant,-8} {t.Status,-12} {t.Millis,6} ms  model {t.ModelCalls,2}  tools {t.ToolCalls,2}  {t.Question}");

    private static string Detail(Span s)
    {
        if (s.Attrs.TryGetValue("error", out string? error)) return "error: " + error;
        return s.Kind switch
        {
            "model" => $"in {s.Num("tokens_in")}, out {s.Num("tokens_out")}",
            "tool" => $"args {(s.Attrs.TryGetValue("args", out string? a) ? a : "")}, result {s.Num("result_chars")} chars",
            _ => "",
        };
    }
}

/// <summary>What each tenant used: runs, model calls, tokens and cost. Tokens are estimates (four characters each), so the cost is too.</summary>
public static class Usage
{
    /// <summary>Price per 1000 tokens, in any unit you like (dollars, kroner, "units"). A local model costs 0.</summary>
    public sealed record Rates(double InPer1k, double OutPer1k)
    {
        public double Cost(long tokensIn, long tokensOut) => tokensIn / 1000.0 * InPer1k + tokensOut / 1000.0 * OutPer1k;
    }

    public sealed record Row(int Runs, int BadRuns, int ModelCalls, int ToolCalls, long TokensIn, long TokensOut, long Millis, double Cost)
    {
        public static readonly Row Zero = new(0, 0, 0, 0, 0, 0, 0, 0);

        public Row Plus(Row o) => new(Runs + o.Runs, BadRuns + o.BadRuns, ModelCalls + o.ModelCalls, ToolCalls + o.ToolCalls,
            TokensIn + o.TokensIn, TokensOut + o.TokensOut, Millis + o.Millis, Cost + o.Cost);

        public long AverageMillis => Runs == 0 ? 0 : Millis / Runs;
    }

    /// <summary>One row per tenant, in alphabetical order.</summary>
    public static SortedDictionary<string, Row> ByTenant(IEnumerable<Trace> traces, Rates rates)
    {
        var rows = new SortedDictionary<string, Row>(StringComparer.Ordinal);
        foreach (Trace t in traces)
        {
            var one = new Row(1, t.Bad ? 1 : 0, t.ModelCalls, t.ToolCalls, t.TokensIn, t.TokensOut, t.Millis, rates.Cost(t.TokensIn, t.TokensOut));
            rows[t.Tenant] = rows.TryGetValue(t.Tenant, out Row? old) ? old.Plus(one) : one;
        }
        return rows;
    }

    public static Row Total(IReadOnlyDictionary<string, Row> rows) => rows.Values.Aggregate(Row.Zero, (sum, r) => sum.Plus(r));

    public static string Render(SortedDictionary<string, Row> rows)
    {
        var sb = new StringBuilder(FormattableString.Invariant(
            $"{"tenant",-10} {"runs",5} {"bad",4} {"model",6} {"tools",6} {"tokens in",10} {"tokens out",10} {"avg ms",7} {"cost",9}\n"));
        foreach (var (tenant, r) in rows) sb.Append(Line(tenant, r));
        sb.Append(Line("TOTAL", Total(rows)));
        return sb.ToString();
    }

    private static string Line(string name, Row r) => FormattableString.Invariant(
        $"{name,-10} {r.Runs,5} {r.BadRuns,4} {r.ModelCalls,6} {r.ToolCalls,6} {r.TokensIn,10} {r.TokensOut,10} {r.AverageMillis,7} {r.Cost,9:0.0000}\n");
}

/// <summary>
/// Four numbers that tell you a system has started to go wrong, each with a limit. A number alone says little, so every
/// number is also shown next to the same number for the window before. Too few runs give no verdict, because three runs
/// cannot show a rate.
/// </summary>
public static class Health
{
    /// <param name="MaxBadRate">The share of runs that failed (0 to 1).</param>
    /// <param name="MaxP95Millis">The time that 95 of 100 runs beat.</param>
    public sealed record Thresholds(double MaxBadRate, long MaxP95Millis, double MaxAvgModelCalls, double MaxModelFailRate, int MinRuns);

    public sealed record Result(int Runs, bool Enough, double BadRate, long P95Millis, double AvgModelCalls, double ModelFailRate,
        IReadOnlyList<string> Alerts);

    public static Result Check(IReadOnlyList<Trace> traces, Thresholds limits)
    {
        int n = traces.Count;
        if (n == 0) return new Result(0, false, 0, 0, 0, 0, []);
        int bad = traces.Count(t => t.Bad);
        int modelCalls = traces.Sum(t => t.ModelCalls);
        int modelFailed = traces.Sum(t => t.FailedModelCalls);
        double badRate = (double)bad / n;
        long p95 = Percentile(traces.Select(t => t.Millis).ToList(), 95);
        double avgCalls = (double)modelCalls / n;
        double failRate = modelCalls == 0 ? 0 : (double)modelFailed / modelCalls;
        bool enough = n >= limits.MinRuns;
        var alerts = new List<string>();
        if (enough)
        {
            if (badRate > limits.MaxBadRate)
                alerts.Add(FormattableString.Invariant($"bad runs: {badRate * 100:0}% of runs, above the limit of {limits.MaxBadRate * 100:0}%"));
            if (p95 > limits.MaxP95Millis)
                alerts.Add($"slow runs: 95 of 100 runs finish within {p95} ms, above the limit of {limits.MaxP95Millis} ms");
            if (avgCalls > limits.MaxAvgModelCalls)
                alerts.Add(FormattableString.Invariant($"many model calls: {avgCalls:0.0} per run on average, above the limit of {limits.MaxAvgModelCalls:0.0}"));
            if (failRate > limits.MaxModelFailRate)
                alerts.Add(FormattableString.Invariant($"model call failures: {failRate * 100:0}% of calls, above the limit of {limits.MaxModelFailRate * 100:0}%"));
        }
        return new Result(n, enough, badRate, p95, avgCalls, failRate, alerts);
    }

    /// <summary>The nearest-rank percentile: sort, take the value at position ceil(p/100 * n). An empty list gives 0.</summary>
    public static long Percentile(IReadOnlyList<long> values, int p)
    {
        if (values.Count == 0) return 0;
        List<long> sorted = values.OrderBy(v => v).ToList();
        int rank = (int)Math.Ceiling(p / 100.0 * sorted.Count);
        return sorted[Math.Max(rank, 1) - 1];
    }

    /// <summary>The window now next to the window before it. <paramref name="before"/> may be null.</summary>
    public static string Render(Result now, Result? before, Thresholds limits)
    {
        bool hasBefore = before is { Runs: > 0 };
        var sb = new StringBuilder();
        sb.Append(FormattableString.Invariant($"{"",-24} {"before",10} {"now",10} {"limit",10}\n"));
        sb.Append(Row("runs", before is null ? "-" : before.Runs.ToString(), now.Runs.ToString(), "min " + limits.MinRuns));
        sb.Append(Row("bad runs", hasBefore ? Pct(before!.BadRate) : "-", Pct(now.BadRate), Pct(limits.MaxBadRate)));
        sb.Append(Row("p95 time (ms)", hasBefore ? before!.P95Millis.ToString() : "-", now.P95Millis.ToString(), limits.MaxP95Millis.ToString()));
        sb.Append(Row("model calls per run", hasBefore ? One(before!.AvgModelCalls) : "-", One(now.AvgModelCalls), One(limits.MaxAvgModelCalls)));
        sb.Append(Row("model call failures", hasBefore ? Pct(before!.ModelFailRate) : "-", Pct(now.ModelFailRate), Pct(limits.MaxModelFailRate)));
        if (!now.Enough)
        {
            sb.Append($"\nToo few runs to judge: {now.Runs} (need at least {limits.MinRuns}).\n");
        }
        else if (now.Alerts.Count == 0)
        {
            sb.Append("\nOK: nothing is above its limit.\n");
        }
        else
        {
            sb.Append('\n');
            foreach (string a in now.Alerts) sb.Append("ALERT  ").Append(a).Append('\n');
        }
        return sb.ToString();
    }

    private static string Row(string name, string before, string now, string limit) =>
        FormattableString.Invariant($"{name,-24} {before,10} {now,10} {limit,10}\n");

    private static string Pct(double rate) => FormattableString.Invariant($"{rate * 100:0}%");

    private static string One(double value) => FormattableString.Invariant($"{value:0.0}");
}
