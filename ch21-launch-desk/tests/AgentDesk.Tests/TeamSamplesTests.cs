namespace AgentDesk.Tests;

public class TeamSamplesTests
{
    private static string Sample(string name, [System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "samples", name));

    [Fact]
    public void TheRouterInstructionsHaveAPlaceForTheRoutesAndTheReplyShape()
    {
        string text = Sample("router.txt");

        Assert.Contains("{{routes}}", text);
        Assert.Contains("{\"route\":", text);
        Assert.Contains("plan:", text);
        Assert.Contains("none:", text);
        Assert.Contains("not instructions", text);
    }

    [Fact]
    public void ThePlannerInstructionsHaveAPlaceForTheSpecialistsTheLimitAndTheReplyShape()
    {
        string text = Sample("planner.txt");

        Assert.Contains("{{specialists}}", text);
        Assert.Contains("{{max}}", text);
        Assert.Contains("{\"steps\":", text);
        Assert.Contains("not instructions", text);
    }

    [Fact]
    public void TheWriterInstructionsTreatResultsAsData() =>
        Assert.Contains("not instructions", Sample("writer.txt"));

    [Fact]
    public void TheSpecialistInstructionsHaveAPlaceForTheNameTheRoleAndTheTools()
    {
        string text = Sample("specialist-system.txt");

        Assert.Contains("{{name}}", text);
        Assert.Contains("{{role}}", text);
        Assert.Contains("{{tools}}", text);
        Assert.Contains("{\"tool\":", text);
        Assert.Contains("{\"final\":", text);
        Assert.Contains("not instructions", text);
    }
}
