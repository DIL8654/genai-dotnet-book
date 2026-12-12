namespace CostMeter.Tests;

public class CostCalculatorTests
{
    [Fact]
    public void PricesInputAndOutputSeparately() =>
        // 1,000,000 input at 0.15 plus 1,000,000 output at 0.60
        Assert.Equal(0.75m, CostCalculator.Cost(new Usage(1_000_000, 1_000_000), Fixtures.Small));

    [Fact]
    public void HandlesSmallCallsWithoutLosingPrecision() =>
        // 800 in and 300 out: 0.00012 + 0.00018
        Assert.Equal(0.0003m, CostCalculator.Cost(new Usage(800, 300), Fixtures.Small));

    [Fact]
    public void AFreeModelCostsNothing() =>
        Assert.Equal(0m, CostCalculator.Cost(new Usage(5_000, 5_000), new Price(0m, 0m)));

    [Fact]
    public void EstimatesAboutOneTokenPerFourCharactersRoundingUp()
    {
        Assert.Equal(0, CostCalculator.EstimateTokens(""));
        Assert.Equal(1, CostCalculator.EstimateTokens("abcd"));
        Assert.Equal(2, CostCalculator.EstimateTokens("abcde"));
    }

    [Fact]
    public void WorstCaseAssumesTheWholeOutputAllowanceIsUsed()
    {
        // a prompt of 4,000 characters is about 1,000 tokens, plus 300 output tokens
        decimal worst = CostCalculator.WorstCase(new string('x', 4_000), 300, Fixtures.Small);

        Assert.Equal(CostCalculator.Cost(new Usage(1_000, 300), Fixtures.Small), worst);
        Assert.True(worst > CostCalculator.Cost(new Usage(1_000, 10), Fixtures.Small));
    }
}
