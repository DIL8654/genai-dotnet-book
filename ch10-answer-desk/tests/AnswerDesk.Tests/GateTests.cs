namespace AnswerDesk.Tests;

public class GateTests
{
    private static List<Hit> Hits(params double[] scores) =>
        scores.Select(s => new Hit(new Chunk("a.md", 0, "T", "text", "cloud"), s)).ToList();

    private static bool[] KeptFlags(List<Decision> decisions) => decisions.Select(d => d.Kept).ToArray();

    [Fact]
    public void ThereIsOneDecisionPerHitInTheSameOrder()
    {
        List<Hit> hits = Hits(0.9, 0.8, 0.2);

        List<Decision> decisions = Gate.Decide(hits, 0.5, 0.5, 5);

        Assert.Equal(3, decisions.Count);
        Assert.Same(hits[0], decisions[0].Hit);
        Assert.Same(hits[2], decisions[2].Hit);
    }

    [Fact]
    public void AScoreBelowTheMinimumIsDropped()
    {
        List<Decision> decisions = Gate.Decide(Hits(0.80, 0.60, 0.40), 0.55, 1.0, 5);

        Assert.Equal(new[] { true, true, false }, KeptFlags(decisions));
        Assert.Contains("below the minimum", decisions[2].Reason);
    }

    [Fact]
    public void AScoreFarBelowTheBestIsDroppedEvenIfItPassesTheMinimum()
    {
        List<Decision> decisions = Gate.Decide(Hits(0.90, 0.85, 0.60), 0.50, 0.12, 5);

        Assert.Equal(new[] { true, true, false }, KeptFlags(decisions));
        Assert.Contains("below the best piece", decisions[2].Reason);
    }

    [Fact]
    public void AScoreExactlyAtTheMinimumOrTheEdgeOfTheWindowIsKept()
    {
        List<Decision> decisions = Gate.Decide(Hits(0.80, 0.70, 0.60), 0.60, 0.20, 5);

        Assert.Equal(new[] { true, true, true }, KeptFlags(decisions));
    }

    [Fact]
    public void AtMostMaxPiecesAreKeptAndTheBestOnesWin()
    {
        List<Decision> decisions = Gate.Decide(Hits(0.90, 0.88, 0.86, 0.84), 0.50, 0.50, 2);

        Assert.Equal(new[] { true, true, false, false }, KeptFlags(decisions));
        Assert.Contains("limit of 2", decisions[2].Reason);
    }

    [Fact]
    public void PiecesDroppedByAnEarlierRuleDoNotUseUpTheLimit()
    {
        List<Decision> decisions = Gate.Decide(Hits(0.90, 0.30, 0.89), 0.50, 0.50, 2);

        Assert.Equal(new[] { true, false, true }, KeptFlags(decisions));
    }

    [Fact]
    public void IfTheBestScoreIsBelowTheMinimumNothingIsKept()
    {
        List<Decision> decisions = Gate.Decide(Hits(0.45, 0.40, 0.30), 0.55, 0.12, 5);

        Assert.Equal(new[] { false, false, false }, KeptFlags(decisions));
    }

    [Fact]
    public void NoHitsMeansNoDecisions() => Assert.Empty(Gate.Decide([], 0.55, 0.12, 4));

    [Fact]
    public void AKeptHitHasNoReason() => Assert.Equal("", Gate.Decide(Hits(0.9), 0.5, 0.1, 1)[0].Reason);
}
