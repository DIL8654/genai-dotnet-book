using static AgentDesk.Tests.EvalReportTests;

namespace AgentDesk.Tests;

public class EvalCompareTests
{
    [Fact]
    public void ACaseThatPassedBeforeAndFailsNowIsARegression()
    {
        var d = EvalCompare.Compare(new EvalReport("a", [R("x", true), R("y", true)]), new EvalReport("b", [R("x", false), R("y", true)]));

        Assert.Equal(new[] { "x" }, d.Regressions);
        Assert.False(d.Clean);
    }

    [Fact]
    public void ACaseThatFailedBeforeAndPassesNowIsFixed()
    {
        var d = EvalCompare.Compare(new EvalReport("a", [R("x", false)]), new EvalReport("b", [R("x", true)]));

        Assert.Equal(new[] { "x" }, d.Fixed);
        Assert.Empty(d.Regressions);
        Assert.True(d.Clean);
    }

    [Fact]
    public void ACaseThatFailsInBothRunsIsNeitherAFixNorARegression()
    {
        var d = EvalCompare.Compare(new EvalReport("a", [R("x", false)]), new EvalReport("b", [R("x", false)]));

        Assert.Empty(d.Fixed);
        Assert.Empty(d.Regressions);
    }

    [Fact]
    public void CasesInOnlyOneRunAreAddedOrRemovedAndNeverRegressions()
    {
        var d = EvalCompare.Compare(new EvalReport("a", [R("old", true)]), new EvalReport("b", [R("new", false)]));

        Assert.Equal(new[] { "new" }, d.Added);
        Assert.Equal(new[] { "old" }, d.Removed);
        Assert.Empty(d.Regressions);
    }

    [Fact]
    public void TheRatesAreTakenFromTheTwoReports()
    {
        var d = EvalCompare.Compare(new EvalReport("a", [R("x", true), R("y", false)]), new EvalReport("b", [R("x", true), R("y", true)]));

        Assert.Equal(0.5, d.BaseRate);
        Assert.Equal(1.0, d.CandidateRate);
    }

    [Fact]
    public void TheTextNamesTheRatesAndTheRegressions()
    {
        var d = EvalCompare.Compare(new EvalReport("a", [R("x", true), R("y", false)]), new EvalReport("b", [R("x", false), R("y", true)]));

        string text = EvalCompare.Render(d);

        Assert.Contains("pass rate: 50% -> 50%", text);
        Assert.Contains("regressions (passed before, fail now): x", text);
        Assert.Contains("fixed (failed before, pass now): y", text);
        Assert.Contains("RESULT: 1 regression(s)", text);
    }

    [Fact]
    public void ACleanComparisonSaysSo()
    {
        string text = EvalCompare.Render(EvalCompare.Compare(new EvalReport("a", [R("x", true)]), new EvalReport("b", [R("x", true)])));

        Assert.Contains("regressions (passed before, fail now): none", text);
        Assert.Contains("RESULT: no regressions", text);
    }

    [Fact]
    public void TheSampleReportsShowOneRegressionAndOneFix()
    {
        var d = EvalCompare.Compare(
            EvalReport.FromJson(File.ReadAllText(Path.Combine(Samples(), "report-before.json"))),
            EvalReport.FromJson(File.ReadAllText(Path.Combine(Samples(), "report-after.json"))));

        Assert.Equal(new[] { "kb-export-limit" }, d.Regressions);
        Assert.Equal(new[] { "globex-domain" }, d.Fixed);
        Assert.Equal(new[] { "kb-password-reset" }, d.Added);
    }
}
