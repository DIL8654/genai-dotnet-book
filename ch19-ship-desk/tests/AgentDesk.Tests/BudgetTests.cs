namespace AgentDesk.Tests;

public class BudgetTests
{
    private static List<Turn> Msgs(params string[] texts) => texts.Select(t => new Turn(Role.User, t)).ToList();

    [Fact]
    public void CallsAndCharactersAreCounted()
    {
        var b = new RunBudget(5, 100, 60_000);

        b.Charge(Msgs("abc", "de"));
        b.Charge(Msgs("f"));

        Assert.Equal(2, b.Calls);
        Assert.Equal(6, b.Chars);
    }

    [Fact]
    public void TheCallAfterTheLastAllowedOneIsRefused()
    {
        var b = new RunBudget(2, 1000, 60_000);
        b.Charge(Msgs("a"));
        b.Charge(Msgs("b"));

        var e = Assert.Throws<BudgetExceededException>(() => b.Charge(Msgs("c")));

        Assert.Contains("more than 2 model calls", e.Message);
        Assert.Equal(2, b.Calls);
    }

    [Fact]
    public void ACallThatWouldGoOverTheCharacterLimitIsRefusedAndNotCounted()
    {
        var b = new RunBudget(10, 10, 60_000);
        b.Charge(Msgs("123456"));

        var e = Assert.Throws<BudgetExceededException>(() => b.Charge(Msgs("12345")));

        Assert.Contains("more than 10 characters", e.Message);
        Assert.Equal(6, b.Chars);
        b.Charge(Msgs("1234"));
        Assert.Equal(10, b.Chars);
    }

    [Fact]
    public void TimeIsMeasuredFromTheStartOfTheRun()
    {
        long now = 1_000;
        var b = new RunBudget(10, 1000, 500, () => now);
        now = 1_500;
        b.Charge(Msgs("a"));

        now = 1_501;

        var e = Assert.Throws<BudgetExceededException>(() => b.Charge(Msgs("b")));
        Assert.Contains("longer than 500 ms", e.Message);
    }

    [Fact]
    public async Task ABudgetedChatDoesNotCallTheModelOnceTheBudgetIsUsed()
    {
        var script = new ScriptedChat("one", "two");
        IChat chat = new BudgetedChat(script, new RunBudget(1, 1000, 60_000));

        Assert.Equal("one", await chat.CompleteAsync(Msgs("hi")));
        await Assert.ThrowsAsync<BudgetExceededException>(() => chat.CompleteAsync(Msgs("again")));

        Assert.Single(script.Sent);
    }

    [Fact]
    public async Task AZeroBudgetStopsTheVeryFirstCall()
    {
        IChat chat = new BudgetedChat(new ScriptedChat("x"), new RunBudget(0, 1000, 60_000));

        await Assert.ThrowsAsync<BudgetExceededException>(() => chat.CompleteAsync(Msgs("hi")));
    }
}
