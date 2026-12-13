namespace AgentDesk.Tests;

public class SamplerTests
{
    internal static Trace Make(string id, string question, string status, string route, params string[] tools)
    {
        var spans = new List<Span> { new(0, -1, "run", "acme", 0, 100, "ok", new Dictionary<string, string>()) };
        foreach (string tool in tools)
            spans.Add(new Span(spans.Count, 0, "tool", tool, 0, 1, "ok", new Dictionary<string, string>()));
        return new Trace(id, "acme", question, route, status, 0, 100, spans);
    }

    [Fact]
    public void TheHashIsTheSameOnEveryMachine()
    {
        Assert.Equal(97, Sampler.StableHash("a"));
        Assert.Equal(3105, Sampler.StableHash("ab"));
        Assert.Equal(0, Sampler.StableHash(""));
    }

    [Fact]
    public void EveryBadRunIsPickedEvenWhenNoGoodRunIs()
    {
        var all = new List<Trace> { Make("a", "q1", "DONE", "kb"), Make("b", "q2", "FAILED", ""), Make("c", "q3", "OVER_BUDGET", "plan") };

        Assert.Equal(new[] { "b", "c" }, Sampler.Pick(all, 0).Select(t => t.Id).ToArray());
    }

    [Fact]
    public void AboutOneGoodRunInNIsPickedAndAlwaysTheSameOnes()
    {
        var all = Enumerable.Range(0, 100).Select(i => Make("run-" + i, "question " + i, "DONE", "kb")).ToList();

        string[] first = Sampler.Pick(all, 10).Select(t => t.Id).ToArray();
        string[] second = Sampler.Pick(all, 10).Select(t => t.Id).ToArray();

        Assert.InRange(first.Length, 1, 29);
        Assert.Equal(first, second);
    }

    [Fact]
    public void ARunWithoutAUsableQuestionIsSkipped()
    {
        var all = new List<Trace> { Make("a", "", "FAILED", ""), Make("b", "(resumed)", "FAILED", ""), Make("c", "real question", "FAILED", "") };

        Assert.Equal(new[] { "c" }, Sampler.Pick(all, 1).Select(t => t.Id).ToArray());
    }

    [Fact]
    public void ADraftFromAGoodRunKeepsTheRouteTheStatusAndTheToolsWithoutRepeats()
    {
        string line = Sampler.Draft(Make("run-1", "What is T-1001?", "DONE", "tickets", "lookup_ticket", "ask_kb", "lookup_ticket"));

        Assert.Equal("{\"id\":\"sample-run-1\",\"tenant\":\"acme\",\"question\":\"What is T-1001?\",\"tags\":[\"sampled\",\"review\"],"
            + "\"route\":\"tickets\",\"status\":\"DONE\",\"tools_called\":[\"lookup_ticket\",\"ask_kb\"]}", line);
    }

    [Fact]
    public void ADraftFromABadRunHasOnlyTheQuestionAndTheTags()
    {
        string line = Sampler.Draft(Make("run-2", "What is T-1001?", "FAILED", "tickets", "lookup_ticket"));

        Assert.Equal("{\"id\":\"sample-run-2\",\"tenant\":\"acme\",\"question\":\"What is T-1001?\","
            + "\"tags\":[\"sampled\",\"review\",\"bad-run\"]}", line);
    }

    [Fact]
    public void ADraftFromAStoppedRunAlsoHasNoExpectationBecauseAnEvaluationNeverApproves()
    {
        string line = Sampler.Draft(Make("run-3", "Open a ticket", "STOPPED", "tickets", "create_ticket"));

        Assert.DoesNotContain("status", line);
        Assert.DoesNotContain("tools_called", line);
    }

    [Fact]
    public void EveryDraftIsAValidLineOfTheEvaluationFile()
    {
        var all = new List<Trace>
        {
            Make("run-1", "What is \"T-1001\"?", "DONE", "tickets", "lookup_ticket"), Make("run-2", "q2", "FAILED", ""),
            Make("run-3", "q3", "REFUSED", "none"), Make("run-4", "q4", "STOPPED", "tickets", "create_ticket"),
        };
        string file = string.Join("\n", all.Select(Sampler.Draft));

        List<EvalCase> cases = EvalParser.Parse(file);

        Assert.Equal(4, cases.Count);
        Assert.Equal(new[] { "lookup_ticket" }, cases[0].ToolsCalled.ToArray());
        Assert.Equal("What is \"T-1001\"?", cases[0].Question);
        Assert.Null(cases[1].Status);
        Assert.Equal("none", cases[2].Route);
    }
}
