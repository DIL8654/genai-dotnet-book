namespace AgentDesk.Tests;

public class TracedToolTests
{
    private static readonly ToolContext Context = new("acme", "r1");

    private static FuncTool Fake(string name, bool approval, Func<IReadOnlyDictionary<string, string>, string> body) =>
        new(name, "a fake tool", ["id"], approval, (args, _) => Task.FromResult(body(args)));

    [Fact]
    public async Task AToolThatRanIsOneSpanWithItsCleanedArgumentsAndTheSizeOfTheResult()
    {
        Tracer t = TracerTests.Make();
        ITool tool = new TracedTool(Fake("lookup_ticket", false, _ => "Ticket T-1001: open"), t);

        string result = await tool.RunAsync(new Dictionary<string, string> { ["id"] = "T-1001", ["note"] = "mail anna@acme.example" }, Context);

        Span s = t.Finish("acme", "q", "kb", "DONE").Spans[0];
        Assert.Equal("Ticket T-1001: open", result);
        Assert.Equal("tool", s.Kind);
        Assert.Equal("lookup_ticket", s.Name);
        Assert.Equal("id=T-1001, note=mail [email]", s.Attrs["args"]);
        Assert.Equal(19L, s.Num("result_chars"));
    }

    [Fact]
    public async Task TheResultItselfIsNotStored()
    {
        Tracer t = TracerTests.Make();
        await new TracedTool(Fake("lookup_ticket", false, _ => "Ticket T-1001: customer phone 004791234567"), t)
            .RunAsync(new Dictionary<string, string> { ["id"] = "T-1001" }, Context);

        Assert.DoesNotContain("91234567", TraceStore.ToJson(t.Finish("acme", "q", "kb", "DONE")));
    }

    [Fact]
    public async Task AToolThatFailsIsAnErrorSpanAndTheFailureIsThrownAgain()
    {
        Tracer t = TracerTests.Make();
        ITool tool = new TracedTool(Fake("create_ticket", true, _ => throw new ArgumentException("missing title")), t);

        await Assert.ThrowsAsync<ArgumentException>(() => tool.RunAsync(new Dictionary<string, string>(), Context));

        Span s = t.Finish("acme", "q", "kb", "DONE").Spans[0];
        Assert.Equal("error", s.Status);
        Assert.Equal("ArgumentException: missing title", s.Attrs["error"]);
    }

    [Fact]
    public void TheWrapperLooksExactlyLikeTheToolInsideIt()
    {
        ITool tool = new TracedTool(Fake("create_ticket", true, _ => ""), TracerTests.Make());

        Assert.Equal("create_ticket", tool.Name);
        Assert.Equal("a fake tool", tool.Description);
        Assert.Equal(new[] { "id" }, tool.Params.ToArray());
        Assert.True(tool.NeedsApproval);
    }

    [Fact]
    public void WrapAllWrapsEveryToolAndKeepsTheirOrder()
    {
        List<ITool> wrapped = TracedTool.WrapAll([Fake("a", false, _ => ""), Fake("b", false, _ => "")], TracerTests.Make());

        Assert.Equal(new[] { "a", "b" }, wrapped.Select(x => x.Name).ToArray());
        Assert.IsType<TracedTool>(wrapped[0]);
    }
}
