using TokenLab;
using Xunit;

namespace TokenLab.Tests;

public class SimilarityTests
{
    [Fact]
    public void SameDirectionScoresOne() =>
        Assert.Equal(1.0, Similarity.Cosine([1f, 2f, 3f], [2f, 4f, 6f]), precision: 6);

    [Fact]
    public void RightAngleScoresZero() =>
        Assert.Equal(0.0, Similarity.Cosine([1f, 0f], [0f, 5f]), precision: 6);

    [Fact]
    public void OppositeDirectionScoresMinusOne() =>
        Assert.Equal(-1.0, Similarity.Cosine([1f, 1f], [-1f, -1f]), precision: 6);

    [Fact]
    public void AllZeroVectorScoresZeroInsteadOfDividingByZero() =>
        Assert.Equal(0.0, Similarity.Cosine([0f, 0f], [1f, 1f]));

    [Fact]
    public void DifferentLengthsAreRejected() =>
        Assert.Throws<ArgumentException>(() => Similarity.Cosine([1f, 2f], [1f, 2f, 3f]));

    [Fact]
    public void RanksBestFirstAndKeepsOnlyTheTop()
    {
        var items = new List<(string Text, float[] Vector)>
        {
            ("far", [0f, 1f]),
            ("close", [1f, 0.1f]),
            ("same", [1f, 0f]),
        };

        var top = Similarity.Rank([1f, 0f], items, top: 2);

        Assert.Equal(new[] { "same", "close" }, top.Select(m => m.Text).ToArray());
    }
}

public class TokenReportTests
{
    [Fact]
    public void PiecesAreSeparatedAndWhitespaceIsVisible() =>
        Assert.Equal("Hello| world|\\n", TokenReport.Pieces(["Hello", " world", "\n"]));

    [Fact]
    public void SummaryShowsCharactersPerToken() =>
        Assert.Equal("4 tokens, 10 characters, 2.5 characters per token", TokenReport.Summary("0123456789", 4));

    [Fact]
    public void CompareShowsTheDifference() =>
        Assert.Equal("estimate 40, model reported 50: off by 10 (20%)", TokenReport.Compare(40, 50));

    [Fact]
    public void CompareSaysWhenTheModelReportedNothing() =>
        Assert.Equal("estimate 40, the model reported no usage", TokenReport.Compare(40, null));
}
