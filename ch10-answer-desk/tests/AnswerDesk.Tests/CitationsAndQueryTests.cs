namespace AnswerDesk.Tests;

public class CitationsAndQueryTests
{
    [Fact]
    public void FindsASingleLabel() => Assert.Equal(new[] { "S1" }, Citations.Labels("Press Enable. [S1]").ToArray());

    [Fact]
    public void FindsLabelsInOneBracketAndInSeveralBrackets() =>
        Assert.Equal(new[] { "S1", "S3", "S2", "S4" }, Citations.Labels("One [S1, S3]. Two [S2][S4].").ToArray());

    [Fact]
    public void EachLabelCountsOnceInTheOrderItFirstAppears() =>
        Assert.Equal(new[] { "S2", "S1" }, Citations.Labels("A [S2]. B [S1]. C [S2].").ToArray());

    [Fact]
    public void IgnoresCaseAndSpaces() =>
        Assert.Equal(new[] { "S1", "S2", "S3" }, Citations.Labels("Yes [ s1 ] and [S2 ; s3]").ToArray());

    [Fact]
    public void TextWithoutALabelHasNoCitations() =>
        Assert.Empty(Citations.Labels("Press Enable. (Source 1) [1] [Sx] S1"));

    private static readonly List<Turn> OneExchange =
        [new Turn(Role.User, "How do I set up SSO?"), new Turn(Role.Assistant, "Open Settings. [S1]")];

    [Fact]
    public void ALongQuestionIsSearchedAsItIs() =>
        Assert.Equal("How long does an export take for a big workspace?",
            QueryBuilder.SearchText(OneExchange, "How long does an export take for a big workspace?"));

    [Fact]
    public void AShortFollowUpGetsThePreviousCustomerQuestionInFront() =>
        Assert.Equal("How do I set up SSO? And on the server?", QueryBuilder.SearchText(OneExchange, "And on the server?"));

    [Fact]
    public void AShortQuestionWithNoHistoryIsSearchedAsItIs() =>
        Assert.Equal("And on the server?", QueryBuilder.SearchText([], "And on the server?"));

    [Fact]
    public void TheNewestCustomerQuestionIsUsed()
    {
        List<Turn> history =
        [
            new Turn(Role.User, "first question here"), new Turn(Role.Assistant, "a"),
            new Turn(Role.User, "second question here"), new Turn(Role.Assistant, "b"),
        ];

        Assert.Equal("second question here And why?", QueryBuilder.SearchText(history, "And why?"));
    }
}
