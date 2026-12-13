namespace AgentDesk.Tests;

public class TracerTests
{
    /// <summary>A tracer whose clock moves 10 ms every time it is read.</summary>
    internal static Tracer Make(string id = "r1")
    {
        long now = 1000;
        return new Tracer(id, () =>
        {
            long value = now;
            now += 10;
            return value;
        });
    }

    [Fact]
    public void ASpanThatStartsInsideAnotherIsItsChild()
    {
        Tracer t = Make();
        t.Begin("run", "acme");
        t.Begin("model", "chat");
        t.End("ok");
        t.Begin("tool", "lookup_ticket");
        t.End("ok");
        t.End("ok");

        Trace trace = t.Finish("acme", "q", "kb", "DONE");

        Assert.Equal(3, trace.Spans.Count);
        Assert.Equal(-1, trace.Spans[0].Parent);
        Assert.Equal(0, trace.Spans[1].Parent);
        Assert.Equal(0, trace.Spans[2].Parent);
        Assert.Equal("model", trace.Spans[1].Kind);
    }

    [Fact]
    public void TheSpansAreInTheOrderTheyStartedEvenThoughTheyEndInTheOtherOrder()
    {
        Tracer t = Make();
        t.Begin("run", "acme");
        t.Begin("model", "chat");
        t.End("ok");
        t.End("ok");

        IReadOnlyList<Span> spans = t.Finish("acme", "q", "kb", "DONE").Spans;

        Assert.Equal("run", spans[0].Kind);
        Assert.Equal("model", spans[1].Kind);
        Assert.True(spans[0].Millis > spans[1].Millis);
    }

    [Fact]
    public void ASpanThatWasNeverEndedIsClosedAsAnError()
    {
        Tracer t = Make();
        t.Begin("run", "acme");
        t.Begin("model", "chat");

        Trace trace = t.Finish("acme", "q", "kb", "ERROR");

        Assert.Equal(2, trace.Spans.Count);
        Assert.Equal("error", trace.Spans[0].Status);
        Assert.Equal("the span was never ended", trace.Spans[1].Attrs["error"]);
    }

    [Fact]
    public async Task RunEndsTheSpanOkAndReturnsTheResult()
    {
        Tracer t = Make();

        string result = await t.RunAsync("tool", "x", () => Task.FromResult("value"));

        Assert.Equal("value", result);
        Assert.Equal("ok", t.Finish("acme", "q", "kb", "DONE").Spans[0].Status);
    }

    [Fact]
    public async Task RunRecordsAFailureAndThrowsItAgain()
    {
        Tracer t = Make();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            t.RunAsync<string>("tool", "x", () => throw new InvalidOperationException("boom")));

        Span s = t.Finish("acme", "q", "", "ERROR").Spans[0];
        Assert.Equal("error", s.Status);
        Assert.Equal("InvalidOperationException: boom", s.Attrs["error"]);
    }

    [Fact]
    public void ATraceHasTheTimesOfItsFirstSpanAndOfTheFinish()
    {
        Tracer t = Make();
        t.Begin("run", "acme");
        t.End("ok");

        Trace trace = t.Finish("acme", "q", "kb", "DONE");

        Assert.Equal(1000L, trace.StartMs);
        Assert.True(trace.EndMs > trace.StartMs);
        Assert.Equal("r1", trace.Id);
    }

    [Fact]
    public void TheQuestionIsCleanedAndOnOneLine() =>
        Assert.Equal("Mail [email] about it", Make().Finish("acme", "Mail anna@acme.example\nabout   it", "kb", "DONE").Question);

    [Fact]
    public void ALongQuestionIsCutAtTwoHundredCharacters()
    {
        Trace trace = Make().Finish("acme", string.Concat(Enumerable.Repeat("word ", 100)), "kb", "DONE");

        Assert.Equal(Tracer.MaxText, trace.Question.Length);
        Assert.EndsWith("…", trace.Question);
    }

    [Fact]
    public void AMissingRouteBecomesAnEmptyText() =>
        Assert.Equal("", Make().Finish("acme", "q", null, "ERROR").Route);

    [Fact]
    public void ToolArgumentsAreShownInAlphabeticalOrderAndCleaned() =>
        Assert.Equal("id=T-1001, note=mail [email]",
            Tracer.ArgsText(new Dictionary<string, string> { ["note"] = "mail anna@acme.example", ["id"] = "T-1001" }));

    [Fact]
    public void AnExceptionIsDescribedByItsNameAndACleanedMessage() =>
        Assert.Equal("InvalidOperationException: bad key [secret]", Tracer.Describe(new InvalidOperationException("bad key sk-abc123def456ghi789")));
}
