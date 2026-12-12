namespace CostMeter.Tests;

public class MeteredChatTests
{
    private static MeteredChat Chat(ScriptedClient model, Ledger ledger, decimal budget)
    {
        TimeProvider clock = Fixtures.ClockAt(Fixtures.Noon);
        return new MeteredChat(model, "example-small", Fixtures.Small, 300, ledger, new BudgetGuard(ledger, budget, clock), clock);
    }

    [Fact]
    public async Task UsesTheTokenCountsTheProviderReportedAndWritesTheLedger()
    {
        var ledger = new Ledger();

        var answer = await Chat(new ScriptedClient("ok", 800, 300), ledger, 1m).AskAsync("acme", "sys", "hello");

        Assert.Equal("reported", answer.Source);
        Assert.Equal(0.0003m, answer.Cost);
        Assert.Single(ledger.Entries);
        Assert.Equal("acme", ledger.Entries[0].Tenant);
        Assert.Equal(800, ledger.Entries[0].InputTokens);
    }

    [Fact]
    public async Task FallsBackToAnEstimateWhenTheProviderReportsNothing()
    {
        var answer = await Chat(new ScriptedClient(new string('a', 40), null, null), new Ledger(), 1m)
            .AskAsync("acme", "1234", "5678");

        Assert.Equal("estimated", answer.Source);
        Assert.Equal(2, answer.Usage.InputTokens);   // 8 characters
        Assert.Equal(10, answer.Usage.OutputTokens); // 40 characters
    }

    [Fact]
    public async Task StopsBeforeTheModelIsCalledWhenTheBudgetIsGone()
    {
        var model = new ScriptedClient("ok", 800, 300);
        // The worst case is about 0.00018, and a real call costs 0.0003, so a budget of 0.0004 allows one call.
        MeteredChat chat = Chat(model, new Ledger(), 0.0004m);

        await chat.AskAsync("acme", "s", "q");
        await Assert.ThrowsAsync<BudgetExceededException>(() => chat.AskAsync("acme", "s", "q"));

        Assert.Equal(1, model.Calls); // the second call never reached the model
    }
}
