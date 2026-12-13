namespace AnswerDesk.Tests;

public class ChecksTests
{
    private static AnswerFlow.Answer Answer(AnswerFlow.Status status, params string[] citedFiles)
    {
        List<AnswerFlow.Source> cited = citedFiles
            .Select((file, i) => new AnswerFlow.Source($"S{i + 1}", new Hit(new Chunk(file, 0, "T", "x", "cloud"), 0.9)))
            .ToList();
        return new AnswerFlow.Answer(status, "text", cited, [], new AnswerFlow.Prepared("q", [], [], null));
    }

    [Fact]
    public void ParsesAnswerAndNotFoundLinesAndSkipsCommentsAndBlankLines()
    {
        List<CheckQuestion> questions = Checks.Parse("# a comment\n\nacme ; answer:a.md, b.json ; How do I do it?\nglobex ; notfound ; What is the capital of Norway?\n");

        Assert.Equal(2, questions.Count);
        Assert.Equal("acme", questions[0].Tenant);
        Assert.Equal(new[] { "a.md", "b.json" }, questions[0].ExpectedFiles.ToArray());
        Assert.Equal("How do I do it?", questions[0].Text);
        Assert.True(questions[1].ExpectsNotFound);
    }

    [Fact]
    public void AQuestionMayContainASemicolon() =>
        Assert.Equal("One; two?", Checks.Parse("acme ; notfound ; One; two?")[0].Text);

    [Fact]
    public void ABadLineIsReportedWithItsNumber()
    {
        ArgumentException second = Assert.Throws<ArgumentException>(() => Checks.Parse("acme ; notfound ; ok\nacme ; maybe ; what?"));
        ArgumentException first = Assert.Throws<ArgumentException>(() => Checks.Parse("only one field"));

        Assert.Contains("line 2", second.Message);
        Assert.Contains("line 1", first.Message);
    }

    [Fact]
    public void AnAnswerExpectationNeedsACitationFromAnExpectedFile()
    {
        CheckQuestion q = Checks.Parse("acme ; answer:a.md ; Q?")[0];

        Assert.True(Checks.Passed(q, Answer(AnswerFlow.Status.Answered, "a.md")));
        Assert.True(Checks.Passed(q, Answer(AnswerFlow.Status.Answered, "other.md", "a.md")));
        Assert.False(Checks.Passed(q, Answer(AnswerFlow.Status.Answered, "other.md")));
        Assert.False(Checks.Passed(q, Answer(AnswerFlow.Status.NotFound)));
        Assert.False(Checks.Passed(q, Answer(AnswerFlow.Status.Uncited)));
    }

    [Fact]
    public void ANotFoundExpectationOnlyPassesOnNotFound()
    {
        CheckQuestion q = Checks.Parse("acme ; notfound ; Q?")[0];

        Assert.True(Checks.Passed(q, Answer(AnswerFlow.Status.NotFound)));
        Assert.False(Checks.Passed(q, Answer(AnswerFlow.Status.Answered, "a.md")));
    }
}
