namespace CostMeter.Tests;

public class LedgerAndBudgetTests
{
    [Fact]
    public void SumsOneTenantsSpendForOneDayOnly()
    {
        var ledger = new Ledger([
            Fixtures.Entry("acme", Fixtures.Noon, 0.004m),
            Fixtures.Entry("acme", Fixtures.Noon.AddSeconds(60), 0.001m),
            Fixtures.Entry("acme", new DateTimeOffset(2026, 12, 11, 23, 59, 59, TimeSpan.Zero), 0.500m), // yesterday
            Fixtures.Entry("globex", Fixtures.Noon, 0.200m),                                              // someone else
        ]);

        Assert.Equal(0.005m, ledger.SpentOn("acme", new DateOnly(2026, 12, 12)));
    }

    [Fact]
    public void AllowsACallThatFitsTheBudget()
    {
        var ledger = new Ledger([Fixtures.Entry("acme", Fixtures.Noon, 0.004m)]);
        var guard = new BudgetGuard(ledger, 0.010m, Fixtures.ClockAt(Fixtures.Noon));

        guard.Check("acme", 0.006m); // exactly the budget: allowed
    }

    [Fact]
    public void RefusesACallThatCouldGoOverTheBudget()
    {
        var ledger = new Ledger([Fixtures.Entry("acme", Fixtures.Noon, 0.004m)]);
        var guard = new BudgetGuard(ledger, 0.010m, Fixtures.ClockAt(Fixtures.Noon));

        var error = Assert.Throws<BudgetExceededException>(() => guard.Check("acme", 0.007m));

        Assert.Contains("acme", error.Message);
    }

    [Fact]
    public void OneTenantsSpendDoesNotBlockAnother()
    {
        var ledger = new Ledger([Fixtures.Entry("acme", Fixtures.Noon, 0.009m)]);

        new BudgetGuard(ledger, 0.010m, Fixtures.ClockAt(Fixtures.Noon)).Check("globex", 0.005m);
    }

    [Fact]
    public void TheBudgetStartsAgainTheNextDay()
    {
        var ledger = new Ledger([Fixtures.Entry("acme", Fixtures.Noon, 0.009m)]);

        new BudgetGuard(ledger, 0.010m, Fixtures.ClockAt(Fixtures.Noon.AddDays(1))).Check("acme", 0.005m);
    }
}
