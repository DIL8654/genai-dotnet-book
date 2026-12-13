namespace AgentDesk.Tests;

public class GuardReportTests
{
    private static Trace T(string id, string tenant, params Span[] guards) => new(id, tenant, "q", "kb", "DONE", 0, 10, guards);

    private static Span G(int id, string rule, string status) =>
        new(id, -1, "guard", rule, 1, 2, status, new Dictionary<string, string> { ["where"] = "x", ["detail"] = "d" });

    [Fact]
    public void NoEventsIsOneClearLine()
    {
        Assert.Equal("No guard events in 1 run(s).\n", GuardReport.Render([T("a", "acme")]));
        Assert.Equal("No guard events in 0 run(s).\n", GuardReport.Render([]));
    }

    [Fact]
    public void EventsAreCountedPerRuleAndTenantInOrder()
    {
        string output = GuardReport.Render([
            T("a", "acme", G(0, "url", "blocked"), G(1, "url", "flagged")),
            T("b", "globex", G(0, "result-override", "blocked")),
            T("c", "acme")]);
        Assert.Contains("guard events in 3 run(s); 2 run(s) had at least one", output);
        string[] lines = output.Split('\n');
        Assert.StartsWith("rule", lines[1]);
        Assert.StartsWith("result-override", lines[2]);
        Assert.Contains("globex", lines[2]);
        Assert.EndsWith("       1        0", lines[2]);
        Assert.StartsWith("url", lines[3]);
        Assert.EndsWith("       1        1", lines[3]);
    }
}
