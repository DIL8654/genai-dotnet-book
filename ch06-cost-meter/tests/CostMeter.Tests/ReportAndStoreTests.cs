namespace CostMeter.Tests;

public class ReportAndStoreTests
{
    private static readonly PriceTable Prices = new(new Dictionary<string, Price>
    {
        ["example-small"] = Fixtures.Small,
        ["example-large"] = new Price(3.00m, 15.00m),
    });

    private static string Line(string report, string start) =>
        report.Split('\n').First(l => l.StartsWith(start));

    [Fact]
    public void TotalsCallsTokensAndCostPerTenant()
    {
        Entry[] entries =
        [
            new(Fixtures.Noon, "acme", "a", "example-small", 800, 300, 0.0003m),
            new(Fixtures.Noon, "acme", "b", "example-small", 800, 300, 0.0003m),
            new(Fixtures.Noon, "globex", "c", "example-small", 100, 50, 0.000045m),
        ];

        string report = Report.Render(entries, Prices, null);

        Assert.Contains("1600", Line(report, "acme"));
        Assert.Contains("600", Line(report, "acme"));
        Assert.Contains("0.000600", Line(report, "acme"));
        Assert.Contains("0.000645", Line(report, "TOTAL"));
    }

    [Fact]
    public void CanRepriceTheSameTokensOnAnotherModel()
    {
        Entry[] entries = [new(Fixtures.Noon, "acme", "a", "gemma3:4b", 1_000_000, 1_000_000, 0m)];

        string report = Report.Render(entries, Prices, "example-large");

        Assert.Contains("As example-large", report);
        Assert.Contains("18.000000", Line(report, "TOTAL")); // 3.00 + 15.00
    }

    [Fact]
    public void LedgerFileKeepsEntriesBetweenRuns()
    {
        string file = Path.Combine(Path.GetTempPath(), $"usage-{Guid.NewGuid():N}.jsonl");
        try
        {
            var first = new Entry(Fixtures.Noon, "acme", "a", "example-small", 800, 300, 0.0003m);
            var second = new Entry(Fixtures.Noon.AddSeconds(5), "globex", "b", "example-small", 10, 5, 0.0000045m);

            LedgerFile.Append(file, first);
            LedgerFile.Append(file, second);

            Assert.Equal([first, second], LedgerFile.Load(file).ToArray());
            Assert.Equal(2, File.ReadAllLines(file).Length);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void AnUnknownModelIsAnErrorNotAFreeCall()
    {
        var error = Assert.Throws<ArgumentException>(() => Prices.PriceFor("mystery-model"));

        Assert.Contains("mystery-model", error.Message);
    }
}
