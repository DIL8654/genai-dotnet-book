namespace AgentDesk.Tests;

public class PlanParserTests
{
    [Fact]
    public void ReadsAPlan()
    {
        PlanParser.Result r = PlanParser.Parse("{\"steps\": [{\"specialist\": \"tickets\", \"task\": \"Look up T-1001.\"}, {\"specialist\": \"kb\", \"task\": \"Explain it.\"}]}");

        Assert.Null(r.Problem);
        Assert.Equal(2, r.Plan!.Steps.Count);
        Assert.Equal(new PlanStep("tickets", "Look up T-1001."), r.Plan.Steps[0]);
        Assert.Equal("kb", r.Plan.Steps[1].Specialist);
    }

    [Fact]
    public void ToleratesACodeFenceAndTextAroundTheJson()
    {
        PlanParser.Result r = PlanParser.Parse("Here is the plan:\n```json\n{\"steps\": [{\"specialist\": \"kb\", \"task\": \"Explain.\"}]}\n```\nDone.");

        Assert.Single(r.Plan!.Steps);
    }

    [Fact]
    public void AnEmptyListIsAPlanWithNoSteps() =>
        Assert.Empty(PlanParser.Parse("{\"steps\": []}").Plan!.Steps);

    [Fact]
    public void MissingFieldsBecomeEmptyTextSoThePlanCheckCanReportThem()
    {
        PlanParser.Result r = PlanParser.Parse("{\"steps\": [{\"specialist\": \"kb\"}, {\"task\": \"x\"}]}");

        Assert.Equal(new PlanStep("kb", ""), r.Plan!.Steps[0]);
        Assert.Equal(new PlanStep("", "x"), r.Plan.Steps[1]);
    }

    [Fact]
    public void TextWithoutJsonIsAProblem()
    {
        Assert.Contains("no JSON object", PlanParser.Parse("I think we should look up the ticket.").Problem);
        Assert.Contains("empty", PlanParser.Parse(null).Problem);
    }

    [Fact]
    public void BrokenJsonIsAProblem() =>
        Assert.NotNull(PlanParser.Parse("{\"steps\": [").Problem);

    [Fact]
    public void AnObjectWithoutAStepsListIsAProblem()
    {
        Assert.Contains("steps", PlanParser.Parse("{\"plan\": []}").Problem);
        Assert.Contains("steps", PlanParser.Parse("{\"steps\": \"kb\"}").Problem);
    }

    [Fact]
    public void AStepThatIsNotAnObjectIsAProblem() =>
        Assert.Contains("not an object", PlanParser.Parse("{\"steps\": [\"kb\"]}").Problem);
}
