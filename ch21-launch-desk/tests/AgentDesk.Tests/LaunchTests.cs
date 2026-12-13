namespace AgentDesk.Tests;

/// <summary>The lab of chapter 21 (the Verdict tests fail in the start project until Verdict is written), and the items of the checklist.</summary>
public class LaunchTests
{
    private static LaunchItem Ok(bool must) => new("a", must, true, "fix a");

    private static LaunchItem Bad(bool must) => new("b", must, false, "fix b");

    private static List<LaunchItem> Items(Dictionary<string, string> m) => LaunchCheck.Items(k => m.GetValueOrDefault(k));

    // ---- the lab: Verdict ----

    [Fact]
    public void AnEmptyListChecksNothing() =>
        Assert.Equal("NOT READY: nothing was checked", LaunchCheck.Verdict(new List<LaunchItem>()));

    [Fact]
    public void AllOkIsReady() =>
        Assert.Equal("READY", LaunchCheck.Verdict(new[] { Ok(true), Ok(false) }));

    [Fact]
    public void AFailedMustStopsTheLaunch() =>
        Assert.Equal("NOT READY: 1 must-fix", LaunchCheck.Verdict(new[] { Ok(true), Bad(true) }));

    [Fact]
    public void MustFailuresAreCountedAndShouldFailuresDoNotChangeThatNumber() =>
        Assert.Equal("NOT READY: 2 must-fix", LaunchCheck.Verdict(new[] { Bad(true), Bad(true), Bad(false) }));

    [Fact]
    public void OnlyShouldFailuresMeanReadyWithGaps() =>
        Assert.Equal("READY WITH GAPS: 2 to improve", LaunchCheck.Verdict(new[] { Bad(false), Ok(true), Bad(false) }));

    [Fact]
    public void ASingleGapIsCountedToo() =>
        Assert.Equal("READY WITH GAPS: 1 to improve", LaunchCheck.Verdict(new[] { Bad(false) }));

    // ---- the items ----

    [Fact]
    public void TheDefaultsAreReadyWithThreeGaps()
    {
        var items = Items(new());
        Assert.Equal(7, items.Count);
        Assert.Equal("READY WITH GAPS: 3 to improve", LaunchCheck.Verdict(items));
    }

    [Fact]
    public void AGuardThatOnlyWarnsIsAMustFix()
    {
        var items = Items(new() { ["GUARD_MODE"] = "warn" });
        Assert.False(items[0].Ok);
        Assert.True(items[0].Must);
        Assert.Equal("set GUARD_MODE=block", items[0].Advice);
    }

    [Fact]
    public void ALooseReleaseGateIsAMustFix() =>
        Assert.False(Items(new() { ["RELEASE_MAX_REGRESSIONS"] = "2" })[2].Ok);

    [Fact]
    public void EverythingSetMeansReady()
    {
        var items = Items(new()
        {
            ["TENANT_DAILY_TOKENS"] = "100000",
            ["COST_CACHE"] = "on",
            ["OBS_PRICE_IN_PER_1K"] = "0.5",
            ["OBS_PRICE_OUT_PER_1K"] = "1.5",
        });
        Assert.Equal("READY", LaunchCheck.Verdict(items));
    }

    [Fact]
    public void ABudgetOverrideAloneCountsAsABudget() =>
        Assert.True(Items(new() { ["TENANT_DAILY_TOKENS_OVERRIDES"] = "acme=1000" })[4].Ok);

    [Fact]
    public void ABadSettingIsOneFailedItemWithItsOwnMessage()
    {
        var items = Items(new() { ["GUARD_MODE"] = "loud" });
        Assert.Single(items);
        Assert.Equal("settings load", items[0].Name);
        Assert.Contains("GUARD_MODE must be block, warn or off", items[0].Advice);
        Assert.Equal("NOT READY: 1 must-fix", LaunchCheck.Verdict(items));
    }

    [Fact]
    public void TheReportHasOneLineForEachItemAndTheVerdict()
    {
        string[] lines = LaunchCheck.Render(Items(new())).TrimEnd('\n').Split('\n');
        Assert.Equal(8, lines.Length);
        Assert.StartsWith("ok    must   guard blocks", lines[0]);
        Assert.Equal("ok    should enough eval cases", lines[3]);
        Assert.StartsWith("gap   should daily budget", lines[4]);
        Assert.Contains("set TENANT_DAILY_TOKENS", lines[4]);
        Assert.Equal("VERDICT: READY WITH GAPS: 3 to improve", lines[7]);
    }

    // ---- the tour ----

    [Fact]
    public void TheTourHasAHeaderAndOneLineForEachStop()
    {
        string[] lines = Tour.Render().TrimEnd('\n').Split('\n');
        Assert.Equal(Tour.Stops.Count + 1, lines.Length);
        Assert.StartsWith("ch   command", lines[0]);
    }

    [Fact]
    public void ChaptersGoUpAndTheLastStopIsTheLaunchCheck()
    {
        Assert.Equal(Tour.Stops.Select(s => s.Chapter).OrderBy(c => c), Tour.Stops.Select(s => s.Chapter));
        Assert.Equal("launch-check", Tour.Stops[^1].Command);
    }
}
