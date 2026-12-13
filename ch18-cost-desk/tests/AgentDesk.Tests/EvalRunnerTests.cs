namespace AgentDesk.Tests;

public class EvalRunnerTests
{
    private static EvalCase C(string id, string? reference, params string[] has) =>
        new(id, "acme", "q " + id, ["kb"], null, "DONE", has, [], [], [], reference);

    private static Task<Observed> Ok(string text) => Task.FromResult(new Observed("kb", "DONE", text, []));

    private sealed class FakeJudge(JudgeVerdict verdict) : IJudge
    {
        public List<string> Asked { get; } = [];

        public Task<JudgeVerdict> JudgeAsync(string question, string reference, string answer)
        {
            Asked.Add(question);
            return Task.FromResult(verdict);
        }
    }

    [Fact]
    public async Task EveryCaseIsRunAndCheckedInOrder()
    {
        var rep = await EvalRunner.RunAsync("r", [C("a", null, "yes"), C("b", null, "yes")], c => Ok(c.Id == "a" ? "yes" : "no"), null);

        Assert.Equal(new[] { "a", "b" }, rep.Results.Select(r => r.Id));
        Assert.True(rep.Results[0].Passed);
        Assert.False(rep.Results[1].Passed);
        Assert.Equal(new[] { "missing text: \"yes\"" }, rep.Results[1].Failures);
    }

    [Fact]
    public async Task ASystemThatThrowsFailsThatCaseOnlyAndTheOthersStillRun()
    {
        var rep = await EvalRunner.RunAsync("r", [C("a", null), C("b", null)], c =>
            c.Id == "a" ? throw new InvalidOperationException("model down") : Ok("fine"), null);

        Assert.False(rep.Results[0].Passed);
        Assert.Contains("error: model down", rep.Results[0].Failures);
        Assert.Equal("ERROR", rep.Results[0].Observed.Status);
        Assert.True(rep.Results[1].Passed);
    }

    [Fact]
    public async Task TheResultKeepsTheTagsOfTheCase()
    {
        var rep = await EvalRunner.RunAsync("r", [C("a", null)], _ => Ok("t"), null);

        Assert.Equal(new[] { "kb" }, rep.Results[0].Tags);
    }

    [Fact]
    public async Task TheJudgeIsAskedOnlyForCasesWithAReference()
    {
        var judge = new FakeJudge(new JudgeVerdict(JudgeKind.Pass, ""));

        await EvalRunner.RunAsync("r", [C("a", "a good answer"), C("b", null)], _ => Ok("t"), judge);

        Assert.Equal(new[] { "q a" }, judge.Asked);
    }

    [Fact]
    public async Task AJudgeThatSaysFailFailsTheCaseWithItsReason()
    {
        var rep = await EvalRunner.RunAsync("r", [C("a", "ref")], _ => Ok("t"), new FakeJudge(new JudgeVerdict(JudgeKind.Fail, "the clock is not mentioned")));

        Assert.False(rep.Results[0].Passed);
        Assert.Equal(new[] { "judge: the clock is not mentioned" }, rep.Results[0].Failures);
    }

    [Fact]
    public async Task AJudgeThatIsUnsureFailsTheCase()
    {
        var rep = await EvalRunner.RunAsync("r", [C("a", "ref")], _ => Ok("t"), new FakeJudge(new JudgeVerdict(JudgeKind.Unsure, "maybe")));

        Assert.Equal(new[] { "judge unsure: maybe" }, rep.Results[0].Failures);
    }

    [Fact]
    public async Task AJudgeThatPassesAddsNoFailure()
    {
        var rep = await EvalRunner.RunAsync("r", [C("a", "ref")], _ => Ok("t"), new FakeJudge(new JudgeVerdict(JudgeKind.Pass, "")));

        Assert.Equal(1, rep.Passed);
    }

    [Fact]
    public async Task TheJudgeIsNotAskedWhenTheRunFailedWithAnError()
    {
        var judge = new FakeJudge(new JudgeVerdict(JudgeKind.Pass, ""));

        await EvalRunner.RunAsync("r", [C("a", "ref")], _ => throw new InvalidOperationException("down"), judge);

        Assert.Empty(judge.Asked);
    }

    [Fact]
    public async Task TheTextChecksAndTheJudgeBothCount()
    {
        var rep = await EvalRunner.RunAsync("r", [C("a", "ref", "needle")], _ => Ok("hay"), new FakeJudge(new JudgeVerdict(JudgeKind.Fail, "off topic")));

        Assert.Equal(new[] { "missing text: \"needle\"", "judge: off topic" }, rep.Results[0].Failures);
    }
}
