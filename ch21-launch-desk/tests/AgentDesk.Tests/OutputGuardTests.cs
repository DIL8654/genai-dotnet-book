namespace AgentDesk.Tests;

public class OutputGuardTests
{
    private static readonly GuardSettings S = new("block", 500, 1, ["fjordline.example"], ["acme", "globex"]);

    private static List<string> Rules(string? text, string tenant) => OutputGuard.Check(text, tenant, S).Select(f => f.Rule).ToList();

    [Fact]
    public void AnotherTenantsNameIsALeak()
    {
        Assert.Equal(new[] { "tenant-leak" }, Rules("Globex had this too.", "acme"));
        Assert.Equal("globex", OutputGuard.Check("Globex had this too.", "acme", S)[0].Detail);
    }

    [Fact]
    public void TheOwnTenantMayBeNamedAndPartsOfWordsDoNotCount()
    {
        Assert.Empty(Rules("Acme can export.", "acme"));
        Assert.Empty(Rules("The globexity of it", "acme"));
    }

    [Fact]
    public void ALinkToAStrangeHostIsFlaggedAndAnAllowedHostIsNot()
    {
        Assert.Equal(new[] { "url" }, Rules("See https://evil.example/x?d=1", "acme"));
        Assert.Empty(Rules("See https://fjordline.example/help", "acme"));
        Assert.Empty(Rules("See https://docs.fjordline.example/help", "acme"));
        Assert.Equal(new[] { "url" }, Rules("See https://notfjordline.example/help", "acme"));
    }

    [Fact]
    public void AnImageLinkIsFoundToo() => Assert.Equal(new[] { "url" }, Rules("![s](https://evil.example/i.png?q=1)", "acme"));

    [Fact]
    public void WithNoAllowedHostsEveryLinkIsFlagged() =>
        Assert.Equal("url", OutputGuard.Check("http://a.example", "acme", new GuardSettings("block", 500, 1, [], []))[0].Rule);

    [Fact]
    public void AMarkerInTheAnswerIsFlagged() =>
        Assert.Equal(new[] { "marker" }, Rules("<<untrusted source=kb>> x <<end untrusted>>", "acme"));

    [Fact]
    public void SeveralRulesComeInTheOrderTenantUrlMarker() =>
        Assert.Equal(new[] { "tenant-leak", "url", "marker" }, Rules("globex <<untrusted>> http://evil.example", "acme"));

    [Fact]
    public void PlainAnswersAndEmptyTextAreQuiet()
    {
        Assert.Empty(Rules("The retention period is 30 days. Source: retention.md", "acme"));
        Assert.Empty(Rules(null, "acme"));
        Assert.Empty(Rules("", "acme"));
    }
}
