namespace TriageDesk.Tests;

public class LoopGuardTests
{
    [Fact]
    public void AllowsExactlyTheMaximumNumberOfSteps()
    {
        var guard = new LoopGuard(3);

        guard.Next();
        guard.Next();
        guard.Next();

        Assert.Equal(3, guard.Steps);
    }

    [Fact]
    public void StopsOnTheStepAfterTheLimit()
    {
        var guard = new LoopGuard(2);
        guard.Next();
        guard.Next();

        var error = Assert.Throws<StepLimitException>(guard.Next);

        Assert.Contains("Stopped after 2 tool steps", error.Message);
    }
}
