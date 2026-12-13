using System.Text;

namespace AgentDesk;

/// <summary>One line of the launch check. Must: a failure stops the launch. Otherwise a failure is only a gap to close soon.</summary>
public sealed record LaunchItem(string Name, bool Must, bool Ok, string Advice);

/// <summary>
/// The command <c>launch-check</c>: the production checklist of the book, as code. It reads the settings of the whole
/// product, turns each rule of thumb into a <see cref="LaunchItem"/>, prints one line for each and ends with one verdict.
/// It needs no model and no database.
/// </summary>
public static class LaunchCheck
{
    /// <summary>The items, in a fixed order. A setting that cannot be read is one failed "settings load" item.</summary>
    public static List<LaunchItem> Items(Func<string, string?> get)
    {
        var items = new List<LaunchItem>();
        try
        {
            GuardSettings guard = GuardSettings.From(get);
            ReleaseSettings release = ReleaseSettings.From(get);
            CostSettings cost = CostSettings.From(get);
            ObsSettings obs = ObsSettings.From(get);
            TenantLimits limits = TenantLimits.From(get);
            items.Add(new LaunchItem("guard blocks", true, guard.Mode == "block", "set GUARD_MODE=block"));
            items.Add(new LaunchItem("tenants listed", true, guard.Tenants.Count > 0, "name the tenants in GUARD_TENANTS"));
            items.Add(new LaunchItem("release gate strict", true, release.MaxRegressions == 0, "set RELEASE_MAX_REGRESSIONS=0"));
            items.Add(new LaunchItem("enough eval cases", false, release.MinCases >= 10, "set RELEASE_MIN_CASES to 10 or more"));
            items.Add(new LaunchItem("daily budget", false, limits.DailyTokens > 0 || limits.Overrides.Count > 0,
                "set TENANT_DAILY_TOKENS or TENANT_DAILY_TOKENS_OVERRIDES"));
            items.Add(new LaunchItem("answer cache", false, cost.Cache, "set COST_CACHE=on"));
            items.Add(new LaunchItem("prices known", false, obs.Rates.InPer1k > 0 || obs.Rates.OutPer1k > 0,
                "set OBS_PRICE_IN_PER_1K and OBS_PRICE_OUT_PER_1K"));
        }
        catch (ArgumentException e)
        {
            items.Add(new LaunchItem("settings load", true, false, e.Message));
        }
        return items;
    }

    /// <summary>
    /// THE LAB. One verdict for the whole list, by four rules in this order:
    /// 1. An empty list is "NOT READY: nothing was checked".
    /// 2. If any item with Must=true is not Ok: "NOT READY: N must-fix" (N = how many such items).
    /// 3. Else if any item is not Ok: "READY WITH GAPS: N to improve" (N = how many).
    /// 4. Else "READY".
    /// </summary>
    public static string Verdict(IReadOnlyList<LaunchItem> items)
    {
        if (items.Count == 0) return "NOT READY: nothing was checked";
        int mustFails = items.Count(i => i.Must && !i.Ok);
        if (mustFails > 0) return $"NOT READY: {mustFails} must-fix";
        int gaps = items.Count(i => !i.Ok);
        if (gaps > 0) return $"READY WITH GAPS: {gaps} to improve";
        return "READY";
    }

    /// <summary>The text of the command: one line for each item, then the verdict.</summary>
    public static string Render(IReadOnlyList<LaunchItem> items)
    {
        var sb = new StringBuilder();
        foreach (LaunchItem i in items)
        {
            string status = i.Ok ? "ok" : (i.Must ? "FAIL" : "gap");
            string line = $"{status,-5} {(i.Must ? "must" : "should"),-6} {i.Name,-20} {(i.Ok ? "" : i.Advice)}";
            sb.Append(line.TrimEnd()).Append('\n');
        }
        sb.Append("VERDICT: ").Append(Verdict(items)).Append('\n');
        return sb.ToString();
    }
}

/// <summary>
/// The command <c>tour</c>: the whole product on one page. For each chapter it names the command to try and what it needs.
/// </summary>
public static class Tour
{
    public sealed record Stop(int Chapter, string Command, string Needs, string Shows);

    public static readonly IReadOnlyList<Stop> Stops =
    [
        new(7, "chunks", "nothing", "a document cut into pieces"),
        new(8, "search", "database", "the pieces closest to a question"),
        new(10, "ask", "both", "a grounded answer with sources"),
        new(11, "agent", "both", "an agent that uses tools"),
        new(12, "team", "both", "a team of specialists with a plan"),
        new(13, "mcp-tools", "both", "tools offered over a protocol"),
        new(15, "eval", "both", "a score for the whole system"),
        new(16, "health", "nothing", "traces, usage and health"),
        new(17, "guard-report", "nothing", "what the guard stopped"),
        new(18, "cost-report", "nothing", "what the cache and cascade saved"),
        new(19, "release-check", "nothing", "go or no-go for a new version"),
        new(20, "tenant-bill", "nothing", "who used what in a day"),
        new(21, "launch-check", "nothing", "the production checklist"),
    ];

    public static string Render()
    {
        var sb = new StringBuilder();
        sb.Append($"{"ch",-4} {"command",-15} {"needs",-9} shows\n");
        foreach (Stop s in Stops) sb.Append($"{s.Chapter,-4} {s.Command,-15} {s.Needs,-9} {s.Shows}\n");
        return sb.ToString();
    }
}
