namespace AgentDesk.Tests;

public class CascadeChatTests
{
    private sealed class FakeChat(Func<IReadOnlyList<Turn>, string> reply) : IChat
    {
        public Task<string> CompleteAsync(IReadOnlyList<Turn> messages) => Task.FromResult(reply(messages));
    }

    private static readonly List<Turn> Q = [new Turn(Role.User, "q")];

    private static Span Only(Tracer t) => t.Finish("acme", "q", "kb", "DONE").OfKind("cascade")[0];

    [Fact]
    public async Task AGoodReplyFromTheSmallModelIsKeptAndTheLargeIsNotCalled()
    {
        int large = 0;
        Tracer t = TracerTests.Make();
        IChat chat = new CascadeChat(new FakeChat(_ => "small"), new FakeChat(_ => { large++; return "large"; }), t);

        Assert.Equal("small", await chat.CompleteAsync(Q));
        Assert.Equal(0, large);
        Assert.Equal("kept", Only(t).Name);
    }

    [Fact]
    public async Task ABlankReplyGoesToTheLargeModel()
    {
        Tracer t = TracerTests.Make();
        IChat chat = new CascadeChat(new FakeChat(_ => " "), new FakeChat(_ => "large"), t);

        Assert.Equal("large", await chat.CompleteAsync(Q));
        Assert.Equal("escalated", Only(t).Name);
        Assert.Equal("blank", Only(t).Attrs["reason"]);
    }

    [Fact]
    public async Task ACutOffReplyGoesToTheLargeModel()
    {
        Tracer t = TracerTests.Make();
        IChat chat = new CascadeChat(new FakeChat(_ => "{\"tool\": \"x\""), new FakeChat(_ => "{\"final\": \"done\"}"), t);

        Assert.Equal("{\"final\": \"done\"}", await chat.CompleteAsync(Q));
        Assert.Equal("cut-off", Only(t).Attrs["reason"]);
    }

    [Fact]
    public async Task AFailedSmallModelGoesToTheLargeModel()
    {
        Tracer t = TracerTests.Make();
        IChat chat = new CascadeChat(new FakeChat(_ => throw new ModelCallException(503, "busy")), new FakeChat(_ => "large"), t);

        Assert.Equal("large", await chat.CompleteAsync(Q));
        Assert.Equal("error", Only(t).Attrs["reason"]);
    }

    [Fact]
    public async Task ABudgetStopIsNotHiddenByTheCascade()
    {
        int large = 0;
        IChat chat = new CascadeChat(new FakeChat(_ => throw new BudgetExceededException("too many calls")),
            new FakeChat(_ => { large++; return "large"; }), TracerTests.Make());

        await Assert.ThrowsAsync<BudgetExceededException>(() => chat.CompleteAsync(Q));
        Assert.Equal(0, large);
    }

    [Fact]
    public async Task AFailureOfTheLargeModelIsNotHidden()
    {
        IChat chat = new CascadeChat(new FakeChat(_ => ""), new FakeChat(_ => throw new ModelCallException(500, "down")), TracerTests.Make());
        await Assert.ThrowsAsync<ModelCallException>(() => chat.CompleteAsync(Q));
    }
}
