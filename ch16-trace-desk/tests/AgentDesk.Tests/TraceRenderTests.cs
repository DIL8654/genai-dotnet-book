namespace AgentDesk.Tests;

public class TraceRenderTests
{
    [Fact]
    public void TheHeaderGivesTheEndAndTheCounts()
    {
        string text = TraceRender.Render(TraceStoreTests.Make("run-1", "DONE"));

        Assert.StartsWith("trace run-1  acme  DONE  route=tickets  4210 ms", text);
        Assert.Contains("model calls 1 (0 failed)", text);
        Assert.Contains("tokens in 250, out 40 (estimated)", text);
        Assert.Contains("tool calls 1", text);
        Assert.Contains("question: What is T-1001?", text);
    }

    [Fact]
    public void AChildIsIndentedUnderItsParent()
    {
        string[] lines = TraceRender.Render(TraceStoreTests.Make("run-1", "DONE")).Split('\n');

        Assert.StartsWith("  run ", lines[3]);
        Assert.StartsWith("    model ", lines[4]);
        Assert.StartsWith("    tool ", lines[5]);
    }

    [Fact]
    public void AModelSpanShowsTokensAndAFailedToolShowsItsError()
    {
        string text = TraceRender.Render(TraceStoreTests.Make("run-1", "DONE"));

        Assert.Contains("in 250, out 40", text);
        Assert.Contains("error: ArgumentException: say \"why\"", text);
    }

    [Fact]
    public void AnEmptyRouteIsShownAsADash()
    {
        Trace t = TraceStoreTests.Make("run-1", "ERROR") with { Route = "" };

        Assert.Contains("route=-", TraceRender.Render(t));
    }

    [Fact]
    public void TheSummaryIsOneLine()
    {
        string line = TraceRender.Summary(TraceStoreTests.Make("run-1", "DONE"));

        Assert.DoesNotContain("\n", line);
        Assert.Contains("run-1", line);
        Assert.Contains("4210 ms", line);
        Assert.Contains("What is T-1001?", line);
    }
}
