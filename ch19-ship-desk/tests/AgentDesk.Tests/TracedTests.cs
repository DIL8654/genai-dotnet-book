namespace AgentDesk.Tests;

public class TracedTests
{
    [Fact]
    public async Task AFinishedRunIsHandedToTheSinkWithItsRouteAndStatus()
    {
        var sink = new List<Trace>();
        Tracer t = TracerTests.Make();

        TeamResult r = await Traced.RunAsync(t, "acme", "What is T-1001?", () =>
        {
            t.Begin("model", "chat");
            t.End("ok", new Dictionary<string, string> { ["tokens_in"] = "10", ["tokens_out"] = "5" });
            return Task.FromResult(new TeamResult(TeamStatus.Done, "It is open.", "tickets", null, []));
        }, sink.Add);

        Assert.Equal("It is open.", r.Text);
        Trace trace = Assert.Single(sink);
        Assert.Equal("tickets", trace.Route);
        Assert.Equal("DONE", trace.Status);
        Assert.Equal("run", trace.Spans[0].Kind);
        Assert.Equal(0, trace.Spans[1].Parent);
        Assert.Equal(1, trace.ModelCalls);
    }

    [Fact]
    public async Task TheStatusNameHasUnderscores()
    {
        var sink = new List<Trace>();

        await Traced.RunAsync(TracerTests.Make(), "acme", "q",
            () => Task.FromResult(new TeamResult(TeamStatus.OverBudget, "stopped", "plan", null, [])), sink.Add);

        Assert.Equal("OVER_BUDGET", sink[0].Status);
        Assert.True(sink[0].Bad);
    }

    [Fact]
    public async Task ARunThatThrowsStillLeavesATraceWithTheStatusError()
    {
        var sink = new List<Trace>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Traced.RunAsync(TracerTests.Make(), "acme", "q",
            () => throw new InvalidOperationException("the tool server died"), sink.Add));

        Trace trace = Assert.Single(sink);
        Assert.Equal("ERROR", trace.Status);
        Assert.Equal("InvalidOperationException: the tool server died", trace.Spans[0].Attrs["error"]);
        Assert.True(trace.Bad);
    }
}
