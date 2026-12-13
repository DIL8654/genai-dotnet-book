namespace AgentDesk.Tests;

public class UsageTests
{
    /// <summary>A trace with this tenant, status and time, one model call and one tool call.</summary>
    internal static Trace T(string id, string tenant, string status, long millis, long tokensIn, long tokensOut) => new(id, tenant, "q", "kb", status, 0, millis,
    [
        new Span(0, -1, "run", tenant, 0, millis, "ok", new Dictionary<string, string>()),
        new Span(1, 0, "model", "chat", 0, 10, "ok", new Dictionary<string, string> { ["tokens_in"] = tokensIn.ToString(), ["tokens_out"] = tokensOut.ToString() }),
        new Span(2, 0, "tool", "ask_kb", 10, 20, "ok", new Dictionary<string, string>()),
    ]);

    private static readonly Usage.Rates Free = new(0, 0);

    [Fact]
    public void TheCostIsTokensInThousandsTimesThePrice()
    {
        var rates = new Usage.Rates(0.5, 1.5);

        Assert.Equal(2.5, rates.Cost(2000, 1000));
        Assert.Equal(0.0, rates.Cost(0, 0));
    }

    [Fact]
    public void TheRowsAreOnePerTenantInAlphabeticalOrder()
    {
        var rows = Usage.ByTenant([T("1", "globex", "DONE", 100, 10, 5), T("2", "acme", "DONE", 200, 20, 5)], Free);

        Assert.Equal(new[] { "acme", "globex" }, rows.Keys.ToArray());
    }

    [Fact]
    public void ARowAddsUpRunsCallsTokensAndTime()
    {
        var rows = Usage.ByTenant([T("1", "acme", "DONE", 100, 10, 5), T("2", "acme", "FAILED", 300, 20, 7)], Free);

        Usage.Row r = rows["acme"];
        Assert.Equal(2, r.Runs);
        Assert.Equal(1, r.BadRuns);
        Assert.Equal(2, r.ModelCalls);
        Assert.Equal(2, r.ToolCalls);
        Assert.Equal(30L, r.TokensIn);
        Assert.Equal(12L, r.TokensOut);
        Assert.Equal(200L, r.AverageMillis);
    }

    [Fact]
    public void TheCostOfARowIsTheCostOfItsTokens()
    {
        var rows = Usage.ByTenant([T("1", "acme", "DONE", 100, 1000, 1000)], new Usage.Rates(1.0, 2.0));

        Assert.Equal(3.0, rows["acme"].Cost);
    }

    [Fact]
    public void TheTotalIsTheSumOfAllRows()
    {
        var rows = Usage.ByTenant([T("1", "acme", "DONE", 100, 10, 5), T("2", "globex", "DONE", 100, 20, 5)], Free);

        Assert.Equal(2, Usage.Total(rows).Runs);
        Assert.Equal(30L, Usage.Total(rows).TokensIn);
    }

    [Fact]
    public void NoTracesGiveNoRowsAndATotalOfZero()
    {
        var rows = Usage.ByTenant(new List<Trace>(), Free);

        Assert.Empty(rows);
        Assert.Equal(0, Usage.Total(rows).Runs);
        Assert.Equal(0L, Usage.Total(rows).AverageMillis);
    }

    [Fact]
    public void TheTableHasAHeaderOneLinePerTenantAndATotal()
    {
        string text = Usage.Render(Usage.ByTenant([T("1", "acme", "DONE", 100, 10, 5)], new Usage.Rates(1, 1)));
        string[] lines = text.TrimEnd('\n').Split('\n');

        Assert.Equal(3, lines.Length);
        Assert.Contains("tenant", lines[0]);
        Assert.StartsWith("acme", lines[1]);
        Assert.StartsWith("TOTAL", lines[2]);
        Assert.Contains("0.0150", lines[1]);
    }
}
