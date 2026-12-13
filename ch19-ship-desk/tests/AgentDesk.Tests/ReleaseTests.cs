using System.Runtime.CompilerServices;

namespace AgentDesk.Tests;

/// <summary>The lab of chapter 19 (the ReleaseGate tests fail in the start project until Decide is written), and the rest of the release tools.</summary>
public class ReleaseTests
{
    private static EvalReport Report(int cases, params int[] failing) =>
        new("r", Enumerable.Range(1, cases)
            .Select(i => new EvalResult("c" + i, [], !failing.Contains(i), [], new Observed("kb", "DONE", "", [])))
            .ToList());

    private static readonly ReleaseSettings S = ReleaseSettings.Defaults();

    private static string Samples([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "samples", "release"));

    private static (int Code, string Text) Check(string candidate)
    {
        var w = new StringWriter();
        int code = ReleaseCheck.Run(Path.Combine(Samples(), "baseline.json"), Path.Combine(Samples(), candidate), S, w);
        return (code, w.ToString());
    }

    [Fact]
    public void ABetterVersionGoes()
    {
        ReleaseDecision d = ReleaseGate.Decide(Report(12, 3), Report(12), S);
        Assert.True(d.Go);
        Assert.Empty(d.Reasons);
    }

    [Fact]
    public void AnEqualVersionGoes() => Assert.True(ReleaseGate.Decide(Report(12, 3), Report(12, 3), S).Go);

    [Fact]
    public void ARegressionStopsTheRelease()
    {
        ReleaseDecision d = ReleaseGate.Decide(Report(12), Report(12, 2, 5), S);
        Assert.False(d.Go);
        Assert.Equal("2 regression(s): c2, c5", d.Reasons[0]);
    }

    [Fact]
    public void SomeRegressionsCanBeAllowedByTheSettings()
    {
        var s = new ReleaseSettings(1, 0.5, 0.5, 10);
        Assert.True(ReleaseGate.Decide(Report(12), Report(12, 2), s).Go);
        Assert.False(ReleaseGate.Decide(Report(12), Report(12, 2, 3), s).Go);
    }

    [Fact]
    public void ALowPassRateStopsTheRelease()
    {
        var s = new ReleaseSettings(99, 0.80, 1.0, 10);
        Assert.Equal(new[] { "pass rate 70% is below the minimum 80%" }, ReleaseGate.Decide(Report(10, 1, 2, 3), Report(10, 1, 2, 3), s).Reasons.ToArray());
    }

    [Fact]
    public void ABigDropStopsTheRelease()
    {
        var s = new ReleaseSettings(99, 0.0, 0.05, 10);
        Assert.Equal(new[] { "pass rate fell by 15 points (limit 5)" }, ReleaseGate.Decide(Report(20), Report(20, 1, 2, 3), s).Reasons.ToArray());
    }

    [Fact]
    public void ADropExactlyAtTheLimitIsAllowed() =>
        Assert.True(ReleaseGate.Decide(Report(20), Report(20, 1), new ReleaseSettings(99, 0.0, 0.05, 10)).Go);

    [Fact]
    public void TooFewCasesProveNothing() =>
        Assert.Equal(new[] { "too few cases: 3 (need at least 10)" }, ReleaseGate.Decide(Report(3), Report(3), S).Reasons.ToArray());

    [Fact]
    public void DeletingACaseIsNotAWayThroughTheGate()
    {
        ReleaseDecision d = ReleaseGate.Decide(Report(12, 12), Report(11), S);
        Assert.False(d.Go);
        Assert.Equal(new[] { "cases removed: c12" }, d.Reasons.ToArray());
    }

    [Fact]
    public void EveryReasonIsGivenInTheFixedOrder() =>
        Assert.Equal(new[]
        {
            "too few cases: 4 (need at least 10)",
            "cases removed: c5",
            "2 regression(s): c1, c2",
            "pass rate 50% is below the minimum 80%",
            "pass rate fell by 50 points (limit 5)",
        }, ReleaseGate.Decide(Report(5), Report(4, 1, 2), S).Reasons.ToArray());

    [Fact]
    public void TheSampleFilesGiveGoAndNoGo()
    {
        Assert.Contains("RELEASE: GO", Check("candidate-good.json").Text);
        Assert.Contains("RELEASE: NO-GO", Check("candidate-bad.json").Text);
    }

    [Fact]
    public void ACheckGivesTheExitCodesOfABuildServer()
    {
        Assert.Equal(0, Check("candidate-good.json").Code);
        var (code, text) = Check("candidate-bad.json");
        Assert.Equal(1, code);
        Assert.Contains("no-go: cases removed:", text);
        Assert.Contains("no-go: 2 regression(s):", text);
        Assert.StartsWith("pass rate: ", Check("candidate-good.json").Text);
    }

    [Fact]
    public void AMissingFileOrANonReportIsOneLineAndTwo()
    {
        var w = new StringWriter();
        Assert.Equal(2, ReleaseCheck.Run("nope.json", Path.Combine(Samples(), "baseline.json"), S, w));
        Assert.StartsWith("error: ", w.ToString());

        string junk = Path.Combine(TraceStoreTests.NewDir(), "junk.json");
        File.WriteAllText(junk, "{\"hello\": 1}");
        var w2 = new StringWriter();
        Assert.Equal(2, ReleaseCheck.Run(junk, junk, S, w2));
        Assert.Equal("error: this is not an evaluation report\n", w2.ToString());
    }

    [Fact]
    public void TheDefaultsAreStrictAndValuesAreRead()
    {
        Assert.Equal(new ReleaseSettings(0, 0.80, 0.05, 10), ReleaseSettings.Defaults());
        Assert.Equal(new ReleaseSettings(2, 0.9, 0.1, 25), ReleaseSettings.From(k => k switch
        {
            "RELEASE_MAX_REGRESSIONS" => "2", "RELEASE_MIN_PASS_RATE" => "0.9", "RELEASE_MAX_DROP" => "0.1", "RELEASE_MIN_CASES" => "25", _ => null,
        }));
    }

    [Fact]
    public void WrongSettingsAreClearErrors()
    {
        Assert.Contains("from 0 to 1", Assert.Throws<ArgumentException>(() => ReleaseSettings.From(k => k == "RELEASE_MIN_PASS_RATE" ? "80" : null)).Message);
        Assert.Contains("from 0 to 1", Assert.Throws<ArgumentException>(() => ReleaseSettings.From(k => k == "RELEASE_MAX_DROP" ? "lots" : null)).Message);
        Assert.Contains("0 or more", Assert.Throws<ArgumentException>(() => ReleaseSettings.From(k => k == "RELEASE_MAX_REGRESSIONS" ? "-1" : null)).Message);
        Assert.Contains("1 or more", Assert.Throws<ArgumentException>(() => ReleaseSettings.From(k => k == "RELEASE_MIN_CASES" ? "0" : null)).Message);
        Assert.Contains("whole number", Assert.Throws<ArgumentException>(() => ReleaseSettings.From(k => k == "RELEASE_MIN_CASES" ? "ten" : null)).Message);
    }

    [Fact]
    public void SecretsAreHiddenAndAMissingValueIsSaidSo()
    {
        Assert.Equal("****", ReleaseCheck.Shown("SEARCH_DB_PASSWORD", "hunter2"));
        Assert.Equal("****", ReleaseCheck.Shown("OPENAI_API_KEY", "sk-123"));
        Assert.Equal("jdbc:postgresql://db/helpdesk", ReleaseCheck.Shown("SEARCH_DB_URL", "jdbc:postgresql://db/helpdesk"));
        Assert.Equal("****", ReleaseCheck.Shown("SEARCH_DB", "Host=db;Username=u;Password=hunter2"));
        Assert.Equal("(not set)", ReleaseCheck.Shown("SEARCH_DB_PASSWORD", null));
        Assert.Equal("(not set)", ReleaseCheck.Shown("SEARCH_DB_PASSWORD", "  "));
    }

    [Fact]
    public void ConfigCheckHasOneLinePerGroupAndFailuresDoNotStopTheRest()
    {
        string good = ReleaseCheck.ConfigCheck(_ => null, new Dictionary<string, string?>());
        Assert.Contains("ok    observability", good);
        Assert.Contains("ok    release", good);
        Assert.EndsWith("RESULT: ok\n", good);

        string bad = ReleaseCheck.ConfigCheck(k => k switch { "GUARD_MODE" => "loud", "RELEASE_MIN_CASES" => "0", _ => null }, new Dictionary<string, string?>());
        Assert.Contains("FAIL  guard", bad);
        Assert.Contains("FAIL  release", bad);
        Assert.Contains("ok    cost", bad);
        Assert.EndsWith("RESULT: 2 problem(s)\n", bad);
    }

    [Fact]
    public void ConfigCheckNeverPrintsASecret()
    {
        string text = ReleaseCheck.ConfigCheck(_ => null, new Dictionary<string, string?> { ["SEARCH_DB_USER"] = "helpdesk", ["SEARCH_DB_PASSWORD"] = "hunter2" });
        Assert.Contains("helpdesk", text);
        Assert.Contains("****", text);
        Assert.DoesNotContain("hunter2", text);
    }

    [Fact]
    public void TheVersionLineHasDefaults()
    {
        Assert.Equal("ship-desk dev commit unknown\n", ReleaseCheck.Version(null, null));
        Assert.Equal("ship-desk 1.2.0 commit abc123\n", ReleaseCheck.Version(" 1.2.0 ", "abc123"));
    }
}
