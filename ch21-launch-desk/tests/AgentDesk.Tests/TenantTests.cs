namespace AgentDesk.Tests;

/// <summary>The lab of chapter 20 (the TokenBucket tests fail in the start project until Refill and TryTake are written), and the tenant tools.</summary>
public class TenantTests
{
    private static readonly long Day = new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    private static readonly long Noon = Day + 12 * 3_600_000L;
    private static readonly DateOnly D = new(2026, 12, 11);
    private static readonly Usage.Rates Rates = new(1.0, 2.0);

    private static Trace Run(string tenant, long start, long tin, long tout)
    {
        var model = new Span(1, 0, "model", "chat", start, start + 5, "ok", new Dictionary<string, string> { ["tokens_in"] = tin.ToString(), ["tokens_out"] = tout.ToString() });
        var tool = new Span(2, 0, "tool", "ask_kb", start, start + 5, "ok", new Dictionary<string, string> { ["tokens_in"] = "999999" });
        return new Trace("r" + start + tenant, tenant, "q", "kb", "DONE", start, start + 10, [model, tool]);
    }

    private static Trace Limited(string tenant, long start) =>
        new("l" + start, tenant, "q", "rate", "LIMITED", start, start, [new Span(0, -1, "limit", "rate", start, start, "ok", new Dictionary<string, string> { ["reason"] = "too fast" })]);

    private static TenantLimits Limits(int rate, int burst, long daily, string overrides) =>
        TenantLimits.From(k => k switch
        {
            "TENANT_RATE_PER_MINUTE" => rate.ToString(), "TENANT_BURST" => burst.ToString(), "TENANT_DAILY_TOKENS" => daily.ToString(),
            "TENANT_DAILY_TOKENS_OVERRIDES" => overrides, _ => null,
        });

    // ---- the lab: the token bucket ----

    [Fact]
    public void TheBucketStartsFullAtTheFirstCall()
    {
        var b = new TokenBucket(3, 1.0);
        Assert.True(b.TryTake(5_000));
        Assert.True(b.TryTake(5_000));
        Assert.True(b.TryTake(5_000));
        Assert.False(b.TryTake(5_000));
    }

    [Fact]
    public void AnEmptyBucketTakesNothingAndGivesNothingBack()
    {
        var b = new TokenBucket(1, 1.0);
        Assert.True(b.TryTake(0));
        Assert.False(b.TryTake(0));
        Assert.False(b.TryTake(0));
        Assert.True(b.TryTake(1_000));
    }

    [Fact]
    public void TokensComeBackWithTimeAtTheRefillRate()
    {
        var b = new TokenBucket(2, 0.5);
        b.TryTake(0);
        b.TryTake(0);
        Assert.False(b.TryTake(1_999));
        Assert.True(b.TryTake(2_000));
        Assert.False(b.TryTake(2_000));
    }

    [Fact]
    public void TheBucketNeverHoldsMoreThanItsCapacity()
    {
        var b = new TokenBucket(2, 10.0);
        b.TryTake(0);
        Assert.True(b.TryTake(3_600_000));
        Assert.True(b.TryTake(3_600_000));
        Assert.False(b.TryTake(3_600_000));
    }

    [Fact]
    public void HalfATokenIsNotEnough()
    {
        var b = new TokenBucket(1, 1.0);
        b.TryTake(0);
        Assert.False(b.TryTake(500));
        Assert.True(b.TryTake(1_000));
    }

    [Fact]
    public void AClockThatGoesBackAddsNothingAndDoesNotMoveTheStart()
    {
        var b = new TokenBucket(1, 1.0);
        b.TryTake(10_000);
        Assert.False(b.TryTake(5_000));
        Assert.False(b.TryTake(10_999));
        Assert.True(b.TryTake(11_000));
    }

    [Fact]
    public void AFailedTryDoesNotUseUpTheWaiting()
    {
        var b = new TokenBucket(1, 1.0);
        b.TryTake(0);
        Assert.False(b.TryTake(400));
        Assert.False(b.TryTake(800));
        Assert.True(b.TryTake(1_000));
    }

    [Fact]
    public void RetryAfterSaysHowLongToWait()
    {
        var b = new TokenBucket(1, 0.5);
        b.TryTake(0);
        Assert.Equal(2_000L, b.RetryAfterMillis(0));
        Assert.Equal(1_500L, b.RetryAfterMillis(500));
        Assert.Equal(0L, b.RetryAfterMillis(2_000));
    }

    [Fact]
    public void ABadCapacityOrRateIsAnError()
    {
        Assert.Throws<ArgumentException>(() => new TokenBucket(0, 1.0));
        Assert.Throws<ArgumentException>(() => new TokenBucket(1, 0));
    }

    // ---- the settings ----

    [Fact]
    public void TheDefaultsAreAModerateRateAndNoDailyLimit()
    {
        TenantLimits l = TenantLimits.Defaults();
        Assert.Equal(30, l.RatePerMinute);
        Assert.Equal(5, l.Burst);
        Assert.Equal(0L, l.DailyLimit("acme"));
        Assert.Equal(TimeZoneInfo.Utc, l.Zone);
    }

    [Fact]
    public void ValuesAndOverridesAreRead()
    {
        TenantLimits l = TenantLimits.From(k => k switch
        {
            "TENANT_RATE_PER_MINUTE" => "60", "TENANT_BURST" => "10", "TENANT_DAILY_TOKENS" => "1000",
            "TENANT_DAILY_TOKENS_OVERRIDES" => "acme=5000, globex=0", _ => null,
        });
        Assert.Equal(60, l.RatePerMinute);
        Assert.Equal(10, l.Burst);
        Assert.Equal(5000L, l.DailyLimit("acme"));
        Assert.Equal(0L, l.DailyLimit("globex"));
        Assert.Equal(1000L, l.DailyLimit("initech"));
    }

    [Fact]
    public void WrongValuesAreClearErrors()
    {
        static string Err(string key, string value) => Assert.Throws<ArgumentException>(() => TenantLimits.From(k => k == key ? value : null)).Message;
        Assert.Contains("1 or more", Err("TENANT_RATE_PER_MINUTE", "0"));
        Assert.Contains("whole number", Err("TENANT_BURST", "many"));
        Assert.Contains("0 or more", Err("TENANT_DAILY_TOKENS", "-5"));
        Assert.Contains("acme=200000", Err("TENANT_DAILY_TOKENS_OVERRIDES", "acme"));
        Assert.Contains("not a whole number", Err("TENANT_DAILY_TOKENS_OVERRIDES", "acme=lots"));
        Assert.Contains("time zone", Err("TENANT_ZONE", "Mars/Base"));
    }

    // ---- the gate ----

    [Fact]
    public void TokensOfOneTenantInOneDayAreSummedFromModelSpansOnly()
    {
        var traces = new[] { Run("acme", Noon, 100, 20), Run("acme", Noon + 1000, 50, 5), Run("globex", Noon, 7, 7) };
        TenantLimits l = TenantLimits.Defaults();
        Assert.Equal(175L, TenantGate.TokensOn(traces, "acme", D, l));
        Assert.Equal(14L, TenantGate.TokensOn(traces, "globex", D, l));
        Assert.Equal(0L, TenantGate.TokensOn(traces, "nobody", D, l));
    }

    [Fact]
    public void AnotherDayDoesNotCountAndTheDayEdgesAreRight()
    {
        var traces = new[] { Run("acme", Day - 1, 100, 0), Run("acme", Day, 10, 0), Run("acme", Day + 86_400_000L - 1, 1, 0), Run("acme", Day + 86_400_000L, 1000, 0) };
        Assert.Equal(11L, TenantGate.TokensOn(traces, "acme", D, TenantLimits.Defaults()));
    }

    [Fact]
    public void ATenantUnderItsBudgetMayRun() =>
        Assert.True(new TenantGate(Limits(60, 5, 1000, "")).Check("acme", [Run("acme", Noon, 100, 100)], Noon).Allowed);

    [Fact]
    public void ATenantAtItsBudgetIsStoppedWithAClearMessage()
    {
        var gate = new TenantGate(Limits(60, 5, 200, ""));
        TenantGate.Verdict v = gate.Check("acme", [Run("acme", Noon, 150, 50)], Noon);
        Assert.False(v.Allowed);
        Assert.Equal("budget", v.Kind);
        Assert.Equal("tenant acme has used 200 of its 200 tokens today. Try again tomorrow, or ask for a bigger budget.", v.Message);
    }

    [Fact]
    public void OneTenantsBudgetNeverStopsAnother()
    {
        var gate = new TenantGate(Limits(60, 5, 200, ""));
        Trace[] traces = [Run("acme", Noon, 500, 500)];
        Assert.False(gate.Check("acme", traces, Noon).Allowed);
        Assert.True(gate.Check("globex", traces, Noon).Allowed);
    }

    [Fact]
    public void ATenantOverrideBeatsTheGeneralLimit()
    {
        var gate = new TenantGate(Limits(60, 5, 100, "acme=1000,globex=0"));
        Trace[] traces = [Run("acme", Noon, 300, 0), Run("globex", Noon, 9999, 0), Run("initech", Noon, 300, 0)];
        Assert.True(gate.Check("acme", traces, Noon).Allowed);
        Assert.True(gate.Check("globex", traces, Noon).Allowed);
        Assert.False(gate.Check("initech", traces, Noon).Allowed);
    }

    [Fact]
    public void ABurstIsAllowedAndThenTheTenantMustWait()
    {
        var gate = new TenantGate(Limits(6, 3, 0, ""));
        for (int i = 0; i < 3; i++) Assert.True(gate.Check("acme", [], Noon).Allowed);
        TenantGate.Verdict v = gate.Check("acme", [], Noon);
        Assert.False(v.Allowed);
        Assert.Equal("rate", v.Kind);
        Assert.Equal("tenant acme is sending too fast. Try again in 10 s.", v.Message);
        Assert.True(gate.Check("acme", [], Noon + 10_000).Allowed);
    }

    [Fact]
    public void AFloodFromOneTenantDoesNotSlowAnother()
    {
        var gate = new TenantGate(Limits(6, 2, 0, ""));
        for (int i = 0; i < 10; i++) gate.Check("acme", [], Noon);
        Assert.False(gate.Check("acme", [], Noon).Allowed);
        Assert.True(gate.Check("globex", [], Noon).Allowed);
        Assert.True(gate.Check("globex", [], Noon).Allowed);
    }

    [Fact]
    public void AStoppedByBudgetRunTakesNoTokenFromTheBucket()
    {
        var gate = new TenantGate(Limits(6, 1, 10, ""));
        Assert.Equal("budget", gate.Check("acme", [Run("acme", Noon, 50, 0)], Noon).Kind);
        Assert.True(gate.Check("acme", [], Noon).Allowed);
    }

    // ---- the bill ----

    [Fact]
    public void OneLinePerTenantWithRunsTokensShareLimitAndCost()
    {
        Trace[] traces = [Run("acme", Noon, 1000, 500), Run("acme", Noon + 100, 1000, 500), Run("globex", Noon, 1000, 0)];
        string[] lines = TenantBill.Render(traces, D, Limits(30, 5, 10_000, "acme=20000"), Rates).Split('\n');
        string Squash(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ");
        Assert.Contains("limited", lines[0]);
        Assert.Equal("acme 2 0 3000 75% 20000 4.0000", Squash(lines[1]));
        Assert.Equal("globex 1 0 1000 25% 10000 1.0000", Squash(lines[2]));
        Assert.Equal("TOTAL 3 0 4000 100% 5.0000", Squash(lines[3]));
    }

    [Fact]
    public void RunsThatTheLimitsStoppedAreCountedApartAndNotAsRuns()
    {
        Trace[] traces = [Run("acme", Noon, 10, 0), Limited("acme", Noon + 1), Limited("acme", Noon + 2)];
        string line = System.Text.RegularExpressions.Regex.Replace(TenantBill.Render(traces, D, TenantLimits.Defaults(), Rates).Split('\n')[1], @"\s+", " ");
        Assert.StartsWith("acme 1 2 10 100% - ", line);
    }

    [Fact]
    public void OnlyTheDayAskedForIsShownAndALimitWithNoRunsStillShows()
    {
        string text = TenantBill.Render([Run("acme", Day - 1000, 10, 0)], D, Limits(30, 5, 0, "initech=500"), Rates);
        Assert.DoesNotContain("acme", text);
        Assert.StartsWith("initech 0 0 0 - 500 ", System.Text.RegularExpressions.Regex.Replace(text.Split('\n')[1], @"\s+", " "));
        Assert.Contains("TOTAL", text);
    }

    [Fact]
    public void TheCommandReadsTheRealTracesForTheDayGiven()
    {
        string dir = TraceStoreTests.NewDir();
        TraceStore.Append(Path.Combine(dir, TraceStore.Traces), Run("acme", Noon, 400, 100));
        var w = new StringWriter();
        Assert.True(OfflineCommands.Run(["tenant-bill", "2026-12-11"], dir, new ObsSettings(Rates, ObsSettings.Defaults().Thresholds, 50, 10), GuardSettings.Defaults(), TenantLimits.Defaults(), w));
        Assert.Contains("acme", w.ToString());
        Assert.Contains("500", w.ToString());
        var w2 = new StringWriter();
        OfflineCommands.Run(["tenant-bill", "2026-12-12"], dir, ObsSettings.Defaults(), GuardSettings.Defaults(), TenantLimits.Defaults(), w2);
        Assert.DoesNotContain("acme", w2.ToString());
    }

    [Fact]
    public void ABadDayIsOneErrorLine()
    {
        var w = new StringWriter();
        OfflineCommands.Run(["tenant-bill", "yesterday"], TraceStoreTests.NewDir(), ObsSettings.Defaults(), GuardSettings.Defaults(), TenantLimits.Defaults(), w);
        Assert.Contains("tenant-bill takes a day like 2026-12-11", w.ToString());
    }
}
