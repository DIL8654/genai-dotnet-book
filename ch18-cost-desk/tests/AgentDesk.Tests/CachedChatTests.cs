namespace AgentDesk.Tests;

public class CachedChatTests
{
    private sealed class FakeChat(Func<IReadOnlyList<Turn>, string> reply) : IChat
    {
        public Task<string> CompleteAsync(IReadOnlyList<Turn> messages) => Task.FromResult(reply(messages));
    }

    private static readonly List<Turn> Q =
        [new Turn(Role.System, new string('x', 40)), new Turn(Role.User, "How long do you keep tickets?")];

    private static ChatCache Cache() => new(10, 100_000, () => 0, null);

    [Fact]
    public async Task TheSecondSameQuestionIsAnsweredFromTheCacheWithoutTheModel()
    {
        int calls = 0;
        Tracer t = TracerTests.Make();
        IChat chat = new CachedChat(new FakeChat(_ => "reply " + ++calls), Cache(), "acme", t);

        Assert.Equal("reply 1", await chat.CompleteAsync(Q));
        Assert.Equal("reply 1", await chat.CompleteAsync(Q));
        Assert.Equal(1, calls);

        List<Span> spans = t.Finish("acme", "q", "kb", "DONE").OfKind("cache");
        Assert.Equal(new[] { "miss", "hit" }, spans.Select(s => s.Name).ToArray());
    }

    [Fact]
    public async Task AHitRecordsTheTokensItSaved()
    {
        Tracer t = TracerTests.Make();
        IChat chat = new CachedChat(new FakeChat(_ => "twelve chars"), Cache(), "acme", t);
        await chat.CompleteAsync(Q);
        await chat.CompleteAsync(Q);

        Span hit = t.Finish("acme", "q", "kb", "DONE").OfKind("cache")[1];

        Assert.Equal((long)Q.Sum(m => Tokens.Of(m)), hit.Num("tokens_in_saved"));
        Assert.Equal((long)Tokens.Estimate("twelve chars"), hit.Num("tokens_out_saved"));
    }

    [Fact]
    public async Task AnotherTenantNeverGetsTheAnswerOfThisOne()
    {
        int calls = 0;
        ChatCache shared = Cache();
        await new CachedChat(new FakeChat(_ => "for acme " + ++calls), shared, "acme", TracerTests.Make()).CompleteAsync(Q);

        string other = await new CachedChat(new FakeChat(_ => "for globex " + ++calls), shared, "globex", TracerTests.Make()).CompleteAsync(Q);

        Assert.Equal("for globex 2", other);
    }

    [Fact]
    public async Task ADifferentQuestionIsAMiss()
    {
        int calls = 0;
        IChat chat = new CachedChat(new FakeChat(_ => "r" + ++calls), Cache(), "acme", TracerTests.Make());
        await chat.CompleteAsync(Q);
        await chat.CompleteAsync([new Turn(Role.User, "something else")]);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ABlankReplyIsNotKept()
    {
        int calls = 0;
        IChat chat = new CachedChat(new FakeChat(_ => { calls++; return "  "; }), Cache(), "acme", TracerTests.Make());
        await chat.CompleteAsync(Q);
        await chat.CompleteAsync(Q);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task AFailureIsNotKeptAndIsThrownAgain()
    {
        int calls = 0;
        IChat chat = new CachedChat(new FakeChat(_ => ++calls == 1 ? throw new ModelCallException(503, "busy") : "ok"), Cache(), "acme", TracerTests.Make());
        await Assert.ThrowsAsync<ModelCallException>(() => chat.CompleteAsync(Q));
        Assert.Equal("ok", await chat.CompleteAsync(Q));
    }

    [Fact]
    public async Task TheTextOfTheAnswerIsNeverInTheTrace()
    {
        Tracer t = TracerTests.Make();
        IChat chat = new CachedChat(new FakeChat(_ => "the secret answer"), Cache(), "acme", t);
        await chat.CompleteAsync(Q);
        await chat.CompleteAsync(Q);
        Assert.DoesNotContain("secret answer", System.Text.Json.JsonSerializer.Serialize(t.Finish("acme", "q", "kb", "DONE")));
    }
}
