namespace AgentDesk.Tests;

public class GuardSettingsTests
{
    private static GuardSettings From(Dictionary<string, string> m) => GuardSettings.From(k => m.GetValueOrDefault(k));

    [Fact]
    public void DefaultsAreSafe()
    {
        GuardSettings s = GuardSettings.Defaults();
        Assert.Equal("block", s.Mode);
        Assert.True(s.Blocks);
        Assert.Equal(500, s.MaxArgChars);
        Assert.Equal(1, s.MaxWrites);
        Assert.Empty(s.AllowedHosts);
        Assert.Equal(new[] { "acme", "globex" }, s.Tenants);
    }

    [Fact]
    public void ValuesAreReadAndListsAreTrimmed()
    {
        GuardSettings s = From(new() { ["GUARD_MODE"] = "WARN", ["GUARD_MAX_ARG_CHARS"] = "80", ["GUARD_ALLOWED_HOSTS"] = " a.example , b.example ,", ["GUARD_TENANTS"] = "x" });
        Assert.Equal("warn", s.Mode);
        Assert.False(s.Blocks);
        Assert.True(s.On);
        Assert.Equal(80, s.MaxArgChars);
        Assert.Equal(new[] { "a.example", "b.example" }, s.AllowedHosts);
        Assert.Equal(new[] { "x" }, s.Tenants);
    }

    [Fact]
    public void OffIsOff() => Assert.False(From(new() { ["GUARD_MODE"] = "off" }).On);

    [Fact]
    public void AWrongModeOrNumberIsAClearError()
    {
        Assert.Contains("block, warn or off", Assert.Throws<ArgumentException>(() => From(new() { ["GUARD_MODE"] = "maybe" })).Message);
        Assert.Contains("whole number", Assert.Throws<ArgumentException>(() => From(new() { ["GUARD_MAX_ARG_CHARS"] = "lots" })).Message);
    }
}
