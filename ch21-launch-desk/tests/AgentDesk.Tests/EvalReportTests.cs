using System.Runtime.CompilerServices;

namespace AgentDesk.Tests;

public class EvalReportTests
{
    internal static string Samples([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "samples", "evals"));

    internal static EvalResult R(string id, bool passed, params string[] tags) =>
        new(id, tags, passed, passed ? [] : ["status: expected DONE, got STOPPED"],
            new Observed("kb", passed ? "DONE" : "STOPPED", "text with \"quotes\"\nand a new line", ["ask_kb"]));

    [Fact]
    public void ThePassRateIsPassedOverTotal()
    {
        var rep = new EvalReport("r", [R("a", true), R("b", true), R("c", false), R("d", false)]);

        Assert.Equal(4, rep.Total);
        Assert.Equal(2, rep.Passed);
        Assert.Equal(0.5, rep.PassRate);
    }

    [Fact]
    public void AnEmptyRunHasTheRateZero() => Assert.Equal(0.0, new EvalReport("r", []).PassRate);

    [Fact]
    public void TheCountsPerTagAreInAlphabeticalOrderAndACaseCountsInEachOfItsTags()
    {
        var rep = new EvalReport("r", [R("a", true, "kb"), R("b", false, "kb", "safety"), R("c", true, "safety")]);

        Assert.Equal(new[] { "kb", "safety" }, rep.ByTag().Keys);
        Assert.Equal(new EvalCount(1, 2), rep.ByTag()["kb"]);
        Assert.Equal(new EvalCount(1, 2), rep.ByTag()["safety"]);
    }

    [Fact]
    public void AReportSurvivesTheRoundTripThroughJson()
    {
        var rep = new EvalReport("run-1", [R("a", true, "kb"), R("b", false, "kb", "safety")]);

        EvalReport back = EvalReport.FromJson(rep.ToJson());

        Assert.Equal("run-1", back.Name);
        Assert.Equal(rep.ToJson(), back.ToJson());
        Assert.Equal("text with \"quotes\"\nand a new line", back.Results[1].Observed.Text);
        Assert.Equal(new[] { "ask_kb" }, back.Results[0].Observed.Tools);
        Assert.False(back.Results[1].Passed);
    }

    [Fact]
    public void AReportWithoutResultsIsRefused()
    {
        var e = Assert.Throws<ArgumentException>(() => EvalReport.FromJson("{\"name\":\"x\"}"));
        Assert.Contains("not an evaluation report", e.Message);
    }

    [Fact]
    public void TheSampleReportsCanBeRead()
    {
        foreach (string f in new[] { "report-before.json", "report-after.json" })
        {
            Assert.True(EvalReport.FromJson(File.ReadAllText(Path.Combine(Samples(), f))).Total > 5);
        }
    }
}
