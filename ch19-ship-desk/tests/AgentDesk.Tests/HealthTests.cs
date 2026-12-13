namespace AgentDesk.Tests;

public class HealthTests
{
    private static readonly Health.Thresholds Limits = new(0.10, 5000, 6, 0.05, 5);

    private static int _serial;

    /// <summary>A run with this status and time and this many model calls; the first <c>failed</c> of them failed.</summary>
    private static Trace Run(string status, long millis, int calls, int failed)
    {
        var spans = new List<Span> { new(0, -1, "run", "acme", 0, millis, "ok", new Dictionary<string, string>()) };
        for (int i = 0; i < calls; i++)
            spans.Add(new Span(i + 1, 0, "model", "chat", 0, 1, i < failed ? "error" : "ok", new Dictionary<string, string>()));
        return new Trace("t" + Interlocked.Increment(ref _serial), "acme", "q", "kb", status, 0, millis, spans);
    }

    private static List<Trace> Many(int n, string status, long millis, int calls) =>
        Enumerable.Range(0, n).Select(_ => Run(status, millis, calls, 0)).ToList();

    [Fact]
    public void ThePercentileIsTheNearestRank()
    {
        var v = new List<long> { 50, 20, 15, 40, 35 };

        Assert.Equal(20L, Health.Percentile(v, 30));
        Assert.Equal(20L, Health.Percentile(v, 40));
        Assert.Equal(35L, Health.Percentile(v, 50));
        Assert.Equal(50L, Health.Percentile(v, 100));
        Assert.Equal(15L, Health.Percentile(v, 1));
    }

    [Fact]
    public void ThePercentileOfNothingIsZero() => Assert.Equal(0L, Health.Percentile(new List<long>(), 95));

    [Fact]
    public void TheNinetyFifthPercentileOfTwentyRunsIsTheNineteenthSlowest()
    {
        var v = Enumerable.Range(1, 20).Select(i => (long)i * 100).ToList();

        Assert.Equal(1900L, Health.Percentile(v, 95));
    }

    [Fact]
    public void AHealthySystemHasNoAlerts()
    {
        Health.Result r = Health.Check(Many(10, "DONE", 1000, 3), Limits);

        Assert.True(r.Enough);
        Assert.Empty(r.Alerts);
        Assert.Equal(0.0, r.BadRate);
        Assert.Equal(3.0, r.AvgModelCalls);
    }

    [Fact]
    public void TooFewRunsGiveNoVerdictEvenWhenEveryRunFailed()
    {
        Health.Result r = Health.Check(Many(4, "FAILED", 1000, 3), Limits);

        Assert.False(r.Enough);
        Assert.Empty(r.Alerts);
        Assert.Equal(4, r.Runs);
    }

    [Fact]
    public void NoRunsAreNotEnoughAndNotAnError()
    {
        Health.Result r = Health.Check(new List<Trace>(), Limits);

        Assert.Equal(0, r.Runs);
        Assert.False(r.Enough);
    }

    [Fact]
    public void TooManyBadRunsRaiseAnAlert()
    {
        List<Trace> runs = Many(8, "DONE", 1000, 3);
        runs.AddRange(Many(2, "OVER_BUDGET", 1000, 3));

        Health.Result r = Health.Check(runs, Limits);

        Assert.Equal(0.2, r.BadRate);
        Assert.Equal(new[] { "bad runs: 20% of runs, above the limit of 10%" }, r.Alerts.ToArray());
    }

    [Fact]
    public void AStoppedRunAndARefusedRunAreNotBad()
    {
        List<Trace> runs = Many(5, "STOPPED", 1000, 3);
        runs.AddRange(Many(5, "REFUSED", 1000, 1));

        Assert.Equal(0.0, Health.Check(runs, Limits).BadRate);
    }

    [Fact]
    public void ARateExactlyAtTheLimitIsNotAnAlert()
    {
        List<Trace> runs = Many(9, "DONE", 1000, 3);
        runs.AddRange(Many(1, "FAILED", 1000, 3));

        Assert.Empty(Health.Check(runs, Limits).Alerts);
    }

    [Fact]
    public void SlowRunsRaiseAnAlertOnTheNinetyFifthPercentile()
    {
        List<Trace> runs = Many(18, "DONE", 1000, 3);
        runs.AddRange(Many(2, "DONE", 9000, 3));

        Health.Result r = Health.Check(runs, Limits);

        Assert.Equal(9000L, r.P95Millis);
        Assert.Equal(new[] { "slow runs: 95 of 100 runs finish within 9000 ms, above the limit of 5000 ms" }, r.Alerts.ToArray());
    }

    [Fact]
    public void ManyModelCallsPerRunRaiseAnAlert()
    {
        Health.Result r = Health.Check(Many(10, "DONE", 1000, 9), Limits);

        Assert.Equal(new[] { "many model calls: 9.0 per run on average, above the limit of 6.0" }, r.Alerts.ToArray());
    }

    [Fact]
    public void FailedModelCallsRaiseAnAlertEvenWhenTheRetriesMadeTheRunsPass()
    {
        var runs = Enumerable.Range(0, 10).Select(_ => Run("DONE", 1000, 4, 1)).ToList();

        Health.Result r = Health.Check(runs, Limits);

        Assert.Equal(0.0, r.BadRate);
        Assert.Equal(0.25, r.ModelFailRate);
        Assert.Equal(new[] { "model call failures: 25% of calls, above the limit of 5%" }, r.Alerts.ToArray());
    }

    [Fact]
    public void TheTextShowsTheWindowBeforeNextToTheWindowNow()
    {
        Health.Result before = Health.Check(Many(10, "DONE", 1000, 3), Limits);
        List<Trace> bad = Many(7, "DONE", 1000, 3);
        bad.AddRange(Many(3, "FAILED", 1000, 3));
        Health.Result now = Health.Check(bad, Limits);

        string text = Health.Render(now, before, Limits);

        Assert.Contains($"{"bad runs",-24} {"0%",10} {"30%",10} {"10%",10}", text);
        Assert.Contains("ALERT  bad runs: 30% of runs, above the limit of 10%", text);
    }

    [Fact]
    public void TheTextSaysSoWhenThereAreTooFewRunsOrNothingIsWrong()
    {
        Assert.Contains("Too few runs to judge: 3 (need at least 5).", Health.Render(Health.Check(Many(3, "DONE", 100, 1), Limits), null, Limits));
        Assert.Contains("OK: nothing is above its limit.", Health.Render(Health.Check(Many(6, "DONE", 100, 1), Limits), null, Limits));
    }
}
