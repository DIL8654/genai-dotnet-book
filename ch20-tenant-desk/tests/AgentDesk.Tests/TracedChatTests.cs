namespace AgentDesk.Tests;

public class TracedChatTests
{
    private sealed class FakeChat(Func<IReadOnlyList<Turn>, string> reply) : IChat
    {
        public Task<string> CompleteAsync(IReadOnlyList<Turn> messages) => Task.FromResult(reply(messages));
    }

    private static readonly List<Turn> Messages =
        [new Turn(Role.System, new string('x', 40)), new Turn(Role.User, "Where is the secret plan?")];

    [Fact]
    public async Task ACallBecomesOneModelSpanWithTheEstimatedTokens()
    {
        Tracer t = TracerTests.Make();
        IChat chat = new TracedChat(new FakeChat(_ => new string('y', 20)), t);

        string reply = await chat.CompleteAsync(Messages);

        Span s = t.Finish("acme", "q", "kb", "DONE").Spans[0];
        Assert.Equal(new string('y', 20), reply);
        Assert.Equal("model", s.Kind);
        Assert.Equal("ok", s.Status);
        Assert.Equal((long)Tokens.Of(Messages), s.Num("tokens_in"));
        Assert.Equal(5L, s.Num("tokens_out"));
    }

    [Fact]
    public async Task AFailedCallIsAnErrorSpanAndTheFailureIsThrownAgain()
    {
        Tracer t = TracerTests.Make();
        IChat chat = new TracedChat(new FakeChat(_ => throw new ModelCallException(503, "busy")), t);

        await Assert.ThrowsAsync<ModelCallException>(() => chat.CompleteAsync(Messages));

        Span s = t.Finish("acme", "q", "kb", "FAILED").Spans[0];
        Assert.Equal("error", s.Status);
        Assert.StartsWith("ModelCallException", s.Attrs["error"]);
    }

    [Fact]
    public async Task TheTextOfTheCallIsNeverStored()
    {
        Tracer t = TracerTests.Make();
        await new TracedChat(new FakeChat(_ => "the answer is hunter2"), t).CompleteAsync(Messages);

        string all = TraceStore.ToJson(t.Finish("acme", "q", "kb", "DONE"));

        Assert.DoesNotContain("secret plan", all);
        Assert.DoesNotContain("hunter2", all);
    }

    [Fact]
    public async Task EveryRetryIsItsOwnSpan()
    {
        Tracer t = TracerTests.Make();
        int calls = 0;
        var flaky = new FakeChat(_ => ++calls < 3 ? throw new ModelCallException(503, "busy") : "ok");
        IChat chat = new RetryingChat(new TracedChat(flaky, t), new RetryPolicy(3, 1, 1), _ => Task.CompletedTask);

        await chat.CompleteAsync(Messages);

        Trace trace = t.Finish("acme", "q", "kb", "DONE");
        Assert.Equal(3, trace.ModelCalls);
        Assert.Equal(2, trace.FailedModelCalls);
    }

    [Fact]
    public async Task ABudgetStopInsideTheTraceIsSeenAsAnErrorSpan()
    {
        Tracer t = TracerTests.Make();
        IChat chat = new TracedChat(new BudgetedChat(new FakeChat(_ => "ok"), new RunBudget(0, 1000, 1000)), t);

        await Assert.ThrowsAsync<BudgetExceededException>(() => chat.CompleteAsync(Messages));

        Assert.StartsWith("BudgetExceededException", t.Finish("acme", "q", "kb", "OVER_BUDGET").Spans[0].Attrs["error"]);
    }
}
