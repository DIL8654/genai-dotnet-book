namespace AgentDesk.Tests;

public class LoopGuardTests
{
    private static readonly AgentSettings Settings = new(4, 2, 1500);

    private static StepRecord Step(int n, string tool, string id) =>
        new(n, "tool", "raw", tool, new Dictionary<string, string> { ["id"] = id }, "result");

    private static AgentAction.CallTool Call(string tool, string id) =>
        new(tool, new Dictionary<string, string> { ["id"] = id });

    [Fact]
    public void AFinalAnswerIsAlwaysAllowed()
    {
        StepRecord[] done = [Step(1, "a", "1"), Step(2, "a", "2"), Step(3, "a", "3"), Step(4, "a", "4")];

        Assert.Equal(LoopGuard.Stop.None, LoopGuard.Check(done, new AgentAction.Finish("done"), Settings));
    }

    [Fact]
    public void ANewCallIsAllowedWhileUnderTheLimits() =>
        Assert.Equal(LoopGuard.Stop.None, LoopGuard.Check([Step(1, "lookup", "1")], Call("lookup", "2"), Settings));

    [Fact]
    public void StopsWhenTheStepLimitIsReached()
    {
        StepRecord[] done = [Step(1, "a", "1"), Step(2, "b", "2"), Step(3, "c", "3"), Step(4, "d", "4")];

        Assert.Equal(LoopGuard.Stop.MaxSteps, LoopGuard.Check(done, Call("e", "5"), Settings));
    }

    [Fact]
    public void StopsWhenTheSameCallWasAlreadyMadeTheAllowedNumberOfTimes()
    {
        StepRecord[] done = [Step(1, "lookup", "1"), Step(2, "lookup", "1")];

        Assert.Equal(LoopGuard.Stop.Repeated, LoopGuard.Check(done, Call("lookup", "1"), Settings));
    }

    [Fact]
    public void TheSameToolWithOtherArgumentsIsNotARepeat()
    {
        StepRecord[] done = [Step(1, "lookup", "1"), Step(2, "lookup", "1")];

        Assert.Equal(LoopGuard.Stop.None, LoopGuard.Check(done, Call("lookup", "2"), Settings));
    }

    [Fact]
    public void WhenBothLimitsApplyTheStepLimitIsReported()
    {
        StepRecord[] done = [Step(1, "x", "1"), Step(2, "x", "1"), Step(3, "x", "1"), Step(4, "x", "1")];

        Assert.Equal(LoopGuard.Stop.MaxSteps, LoopGuard.Check(done, Call("x", "1"), Settings));
    }

    [Fact]
    public void AnInvalidReplyIsNotARepeatButStillUsesAStep()
    {
        Assert.Equal(LoopGuard.Stop.None, LoopGuard.Check([Step(1, "a", "1")], new AgentAction.Invalid("bad"), Settings));
        StepRecord[] full = [Step(1, "a", "1"), Step(2, "a", "2"), Step(3, "a", "3"), Step(4, "a", "4")];
        Assert.Equal(LoopGuard.Stop.MaxSteps, LoopGuard.Check(full, new AgentAction.Invalid("bad"), Settings));
    }
}
