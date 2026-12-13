namespace AgentDesk.Tests;

public class CostSettingsTests
{
    [Fact]
    public void TheCacheAndTheCascadeAreOffByDefault()
    {
        CostSettings s = CostSettings.Defaults();
        Assert.False(s.Cache);
        Assert.False(s.Cascade);
        Assert.Equal(3600L, s.TtlSeconds);
        Assert.Equal(200, s.MaxEntries);
    }

    [Fact]
    public void ValuesAreRead()
    {
        CostSettings s = CostSettings.From(k => k switch
        {
            "COST_CACHE" => "ON",
            "COST_CACHE_TTL_SECONDS" => "60",
            "COST_CACHE_MAX_ENTRIES" => "5",
            "COST_LARGE_MODEL" => " gemma3:12b ",
            _ => null,
        });
        Assert.True(s.Cache);
        Assert.Equal(60L, s.TtlSeconds);
        Assert.Equal(5, s.MaxEntries);
        Assert.Equal("gemma3:12b", s.LargeModel);
        Assert.True(s.Cascade);
    }

    [Fact]
    public void WrongValuesAreClearErrors()
    {
        Assert.Contains("on or off", Assert.Throws<ArgumentException>(() => CostSettings.From(k => k == "COST_CACHE" ? "maybe" : null)).Message);
        Assert.Contains("whole number", Assert.Throws<ArgumentException>(() => CostSettings.From(k => k == "COST_CACHE_TTL_SECONDS" ? "soon" : null)).Message);
        Assert.Contains("1 or more", Assert.Throws<ArgumentException>(() => CostSettings.From(k => k == "COST_CACHE_MAX_ENTRIES" ? "0" : null)).Message);
    }
}
