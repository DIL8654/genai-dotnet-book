namespace AgentDesk.Tests;

public class RetryingChatTests
{
    private static readonly List<Turn> Hi = [new Turn(Role.User, "hi")];

    /// <summary>Fails with the given exceptions, one per call, then answers "ok".</summary>
    private sealed class Flaky(params Exception[] failures) : IChat
    {
        public int Calls { get; private set; }

        public Task<string> CompleteAsync(IReadOnlyList<Turn> messages)
        {
            if (Calls < failures.Length) throw failures[Calls++];
            Calls++;
            return Task.FromResult("ok");
        }
    }

    private readonly List<long> _waits = [];
    private readonly RetryPolicy _policy = new(3, 100, 1000);

    private RetryingChat Retrying(IChat inner) => new(inner, _policy, ms => { _waits.Add(ms); return Task.CompletedTask; });

    private static ModelCallException Status(int code) => new(code, $"HTTP {code}");

    [Fact]
    public async Task ACallThatWorksIsNotWaitedFor()
    {
        var flaky = new Flaky();

        Assert.Equal("ok", await Retrying(flaky).CompleteAsync(Hi));

        Assert.Equal(1, flaky.Calls);
        Assert.Empty(_waits);
    }

    [Fact]
    public async Task AFailureThatCanGoAwayIsTriedAgainAfterTheBackoff()
    {
        var flaky = new Flaky(Status(503), Status(429));

        Assert.Equal("ok", await Retrying(flaky).CompleteAsync(Hi));

        Assert.Equal(3, flaky.Calls);
        Assert.Equal(new long[] { 100, 200 }, _waits.ToArray());
    }

    [Fact]
    public async Task AfterTheLastAttemptTheLastErrorGoesToTheCaller()
    {
        var flaky = new Flaky(Status(503), Status(503), Status(502));

        var e = await Assert.ThrowsAsync<ModelCallException>(() => Retrying(flaky).CompleteAsync(Hi));

        Assert.Contains("502", e.Message);
        Assert.Equal(3, flaky.Calls);
        Assert.Equal(2, _waits.Count);
    }

    [Fact]
    public async Task AFailureThatWillRepeatIsNotTriedAgain()
    {
        var flaky = new Flaky(Status(401));

        var e = await Assert.ThrowsAsync<ModelCallException>(() => Retrying(flaky).CompleteAsync(Hi));

        Assert.Contains("401", e.Message);
        Assert.Equal(1, flaky.Calls);
        Assert.Empty(_waits);
    }

    [Fact]
    public async Task AFailureWeCannotNameIsNotTriedAgain()
    {
        var flaky = new Flaky(new InvalidOperationException("something odd"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Retrying(flaky).CompleteAsync(Hi));

        Assert.Equal(1, flaky.Calls);
    }

    [Fact]
    public async Task ANetworkErrorUnderneathCountsAsNoAnswer()
    {
        var flaky = new Flaky(new InvalidOperationException("call failed", new IOException("Connection refused")));

        Assert.Equal("ok", await Retrying(flaky).CompleteAsync(Hi));

        Assert.Equal(2, flaky.Calls);
    }

    [Fact]
    public async Task AnHttpErrorWithAStatusIsReadFromTheException()
    {
        var flaky = new Flaky(new HttpRequestException("busy", null, System.Net.HttpStatusCode.ServiceUnavailable));

        Assert.Equal("ok", await Retrying(flaky).CompleteAsync(Hi));

        Assert.Equal(2, flaky.Calls);
    }

    [Fact]
    public async Task ABudgetStopIsNeverRetried()
    {
        var flaky = new Flaky(new BudgetExceededException("the run made more than 3 model calls"));

        await Assert.ThrowsAsync<BudgetExceededException>(() => Retrying(flaky).CompleteAsync(Hi));

        Assert.Equal(1, flaky.Calls);
    }

    private sealed class ProviderError(int status) : Exception("provider error")
    {
        public int Status { get; } = status;
    }

    [Fact]
    public void AStatusIsFoundByTheUsualPropertyNameAlsoUnderAWrapper()
    {
        Assert.Equal(429, RetryingChat.StatusOf(new ProviderError(429)));
        Assert.Equal(503, RetryingChat.StatusOf(new InvalidOperationException("wrapped", new ProviderError(503))));
        Assert.Equal(-1, RetryingChat.StatusOf(new InvalidOperationException("plain")));
    }

    [Fact]
    public async Task EveryRetryIsACountedCallWhenTheBudgetIsInsideTheRetry()
    {
        var flaky = new Flaky(Status(503), Status(503));
        var budget = new RunBudget(10, 1000, 60_000);

        await Retrying(new BudgetedChat(flaky, budget)).CompleteAsync(Hi);

        Assert.Equal(3, budget.Calls);
    }
}
