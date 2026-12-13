namespace AgentDesk.Tests;

public class PlanCheckTests
{
    private static readonly string[] Known = ["kb", "tickets"];

    private static Plan MakePlan(params string[] pairs)
    {
        var steps = new List<PlanStep>();
        for (int i = 0; i < pairs.Length; i += 2) steps.Add(new PlanStep(pairs[i], pairs[i + 1]));
        return new Plan(steps);
    }

    [Fact]
    public void AGoodPlanHasNoProblems() =>
        Assert.Empty(PlanCheck.Validate(MakePlan("tickets", "Look up T-1001.", "kb", "Explain its error."), Known, 4));

    [Fact]
    public void APlanWithNoStepsIsReported() =>
        Assert.Equal(new[] { "The plan has no steps." }, PlanCheck.Validate(MakePlan(), Known, 4));

    [Fact]
    public void APlanWithTooManyStepsIsReported() =>
        Assert.Equal(new[] { "The plan has 3 steps; the most allowed is 2." }, PlanCheck.Validate(MakePlan("kb", "a", "kb", "b", "kb", "c"), Known, 2));

    [Fact]
    public void APlanAtTheLimitIsAccepted() =>
        Assert.Empty(PlanCheck.Validate(MakePlan("kb", "a", "kb", "b"), Known, 2));

    [Fact]
    public void AnUnknownSpecialistIsReportedWithItsStepNumber() =>
        Assert.Equal(new[] { "Step 2: unknown specialist billing." }, PlanCheck.Validate(MakePlan("kb", "Explain.", "billing", "Refund it."), Known, 4));

    [Fact]
    public void AnEmptyTaskIsReported() =>
        Assert.Equal(new[] { "Step 1: the task is empty." }, PlanCheck.Validate(MakePlan("kb", "   "), Known, 4));

    [Fact]
    public void ARepeatedStepIsReportedWithTheEarlierStepNumber() =>
        Assert.Equal(new[] { "Step 3 repeats step 1." },
            PlanCheck.Validate(MakePlan("kb", "Explain SSO-102.", "tickets", "Look up T-1001.", "kb", "Explain SSO-102."), Known, 4));

    [Fact]
    public void TheSameSpecialistWithAnotherTaskIsNotARepeat() =>
        Assert.Empty(PlanCheck.Validate(MakePlan("kb", "Explain SSO-102.", "kb", "Explain error 429."), Known, 4));

    [Fact]
    public void EveryProblemIsReportedInOrder() =>
        Assert.Equal(
            new[]
            {
                "The plan has 3 steps; the most allowed is 2.",
                "Step 1: unknown specialist billing.",
                "Step 2: the task is empty.",
                "Step 3: unknown specialist billing.",
                "Step 3 repeats step 1.",
            },
            PlanCheck.Validate(MakePlan("billing", "Refund.", "kb", "", "billing", "Refund."), Known, 2));
}
