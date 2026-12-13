namespace AgentDesk.Tests;

public class ObsSettingsTests
{
    [Fact]
    public void MissingVariablesTakeTheDefaults()
    {
        ObsSettings s = ObsSettings.Defaults();

        Assert.Equal(50, s.Window);
        Assert.Equal(10, s.SampleEvery);
        Assert.Equal(0.10, s.Thresholds.MaxBadRate);
        Assert.Equal(20, s.Thresholds.MinRuns);
        Assert.Equal(0.0, s.Rates.InPer1k);
    }

    [Fact]
    public void TheVariablesOverrideTheDefaults()
    {
        var p = new Dictionary<string, string>
        {
            ["OBS_WINDOW"] = "5", ["OBS_MAX_P95_MS"] = "1500", ["OBS_PRICE_IN_PER_1K"] = "0.25", ["OBS_MAX_MODEL_FAIL_RATE"] = " 0.2 ",
        };

        ObsSettings s = ObsSettings.From(k => p.GetValueOrDefault(k));

        Assert.Equal(5, s.Window);
        Assert.Equal(1500L, s.Thresholds.MaxP95Millis);
        Assert.Equal(0.25, s.Rates.InPer1k);
        Assert.Equal(0.2, s.Thresholds.MaxModelFailRate);
    }

    [Fact]
    public void AValueThatIsNotANumberNamesTheVariable()
    {
        var e = Assert.Throws<ArgumentException>(() => ObsSettings.From(k => k == "OBS_WINDOW" ? "ten" : null));

        Assert.Contains("OBS_WINDOW must be a number", e.Message);
    }
}
