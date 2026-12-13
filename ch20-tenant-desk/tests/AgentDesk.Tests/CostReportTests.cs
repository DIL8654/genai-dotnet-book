namespace AgentDesk.Tests;

public class CostReportTests
{
    private static readonly Dictionary<string, string> None = [];
    private static readonly Usage.Rates Rates = new(1.0, 2.0);

    private static Span S(int id, string kind, string name, long ms, Dictionary<string, string>? attrs = null) =>
        new(id, 0, kind, name, 0, ms, "ok", attrs ?? None);

    private static Trace T(string id, string tenant, params Span[] spans) => new(id, tenant, "q", "kb", "DONE", 0, 100, spans);

    [Fact]
    public void WithoutCacheOrCascadeSpansItSaysSoAndStillShowsTheTime()
    {
        string text = CostReport.Render([T("a", "acme", S(1, "model", "chat", 100))], Rates);
        Assert.Contains("No cache or cascade spans in 1 run(s).", text);
        Assert.Contains("model chat", text);
    }

    [Fact]
    public void HitsMissesRateAndSavedTokensAreCountedPerTenant()
    {
        var saved = new Dictionary<string, string> { ["tokens_in_saved"] = "1000", ["tokens_out_saved"] = "500" };
        Trace a = T("a", "acme", S(1, "cache", "miss", 1), S(2, "model", "chat", 50), S(3, "cache", "hit", 1, saved), S(4, "cache", "hit", 1, saved));
        Trace g = T("b", "globex", S(1, "cache", "miss", 1));

        string[] lines = CostReport.Render([a, g], Rates).Split('\n');

        Assert.Contains("hit rate", lines[0]);
        Assert.Contains("cost saved", lines[0]);
        Assert.StartsWith("acme", lines[1]);
        Assert.Contains("67%", lines[1]);
        Assert.Contains("3000", lines[1]);
        Assert.EndsWith("4.0000", lines[1]);
        Assert.StartsWith("globex", lines[2]);
        Assert.Contains("0%", lines[2]);
        Assert.StartsWith("TOTAL", lines[3]);
        Assert.Contains("50%", lines[3]);
    }

    [Fact]
    public void ATenantWithNoLookupsHasADashForTheRate()
    {
        string text = CostReport.Render([T("a", "acme", S(1, "cascade", "kept", 1))], Rates);
        Assert.Contains(" -", text.Split('\n')[1]);
    }

    [Fact]
    public void KeptAndEscalatedAreCounted()
    {
        var reason = new Dictionary<string, string> { ["reason"] = "blank" };
        string text = CostReport.Render([T("a", "acme", S(1, "cascade", "kept", 1), S(2, "cascade", "kept", 1), S(3, "cascade", "escalated", 1, reason))], Rates);
        Assert.Contains(" 2 1 ", System.Text.RegularExpressions.Regex.Replace(text.Split('\n')[1], @"\s+", " "));
    }

    [Fact]
    public void TheTimeTableIsSortedByTotalTimeWithShareAndPercentiles()
    {
        Trace t = T("a", "acme", S(1, "model", "chat", 100), S(2, "model", "chat", 300), S(3, "tool", "ask_kb", 100), S(4, "run", "acme", 500));

        string[] lines = CostReport.Render([t], Rates).Split('\n');

        int head = Array.FindIndex(lines, l => l.StartsWith("where the time goes"));
        Assert.StartsWith("model chat", lines[head + 1]);
        Assert.Contains("80%", lines[head + 1]);
        Assert.Contains("400", lines[head + 1]);
        Assert.StartsWith("tool ask_kb", lines[head + 2]);
        Assert.Contains("20%", lines[head + 2]);
        Assert.Equal(head + 4, lines.Length);
    }

    [Fact]
    public void NoTracesIsStillOneReadableReport()
    {
        string text = CostReport.Render([], Rates);
        Assert.Contains("No cache or cascade spans in 0 run(s).", text);
        Assert.Contains("(no model or tool spans)", text);
    }
}
