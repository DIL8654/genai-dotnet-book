namespace AnswerDesk.Tests;

public class ChunkerTests
{
    private static Section Sec(string title, string text) => new(title, text, "cloud");

    [Fact]
    public void JoinsParagraphsUpToTheLimitAndStartsANewPiece()
    {
        List<Chunk> chunks = Chunker.Split("a.md", [Sec("T", "aaaa aaaa.\n\nbbbb bbbb.\n\ncccc cccc.")], 25, 0);

        Assert.Equal(new[] { "aaaa aaaa.\n\nbbbb bbbb.", "cccc cccc." }, chunks.Select(c => c.Text).ToArray());
    }

    [Fact]
    public void EveryPieceKeepsTheTitleTheProductAndTheSource()
    {
        List<Chunk> chunks = Chunker.Split("a.md", [Sec("Export > Limits", "One.\n\nTwo.\n\nThree.")], 6, 0);

        Assert.Equal(3, chunks.Count);
        Assert.All(chunks, c =>
        {
            Assert.Equal("Export > Limits", c.Title);
            Assert.Equal("cloud", c.Product);
            Assert.Equal("a.md", c.Source);
        });
        Assert.StartsWith("Export > Limits\n", chunks[0].EmbeddingInput);
    }

    [Fact]
    public void IndexesRunStraightAcrossSections()
    {
        List<Chunk> chunks = Chunker.Split("a.md", [Sec("A", "one"), Sec("B", "two"), Sec("C", "three")], 100, 0);

        Assert.Equal(new[] { 0, 1, 2 }, chunks.Select(c => c.Index).ToArray());
        Assert.Equal(new[] { "A", "B", "C" }, chunks.Select(c => c.Title).ToArray());
    }

    [Fact]
    public void ALongParagraphIsCutAtSentencesNeverInTheMiddleOfOne()
    {
        string text = "First sentence is here. Second sentence is here. Third sentence is here. Fourth sentence is here.";

        List<Chunk> chunks = Chunker.Split("a.md", [Sec("T", text)], 50, 0);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c =>
        {
            Assert.True(c.Text.Length <= 50);
            Assert.EndsWith(".", c.Text);
            Assert.True(char.IsUpper(c.Text[0]));
        });
        Assert.Equal(text, string.Join(" ", chunks.Select(c => c.Text)));
    }

    [Fact]
    public void OverlapRepeatsTheEndOfOnePieceAtTheStartOfTheNext()
    {
        List<Chunk> chunks = Chunker.Split("a.md", [Sec("T", "Alpha one. Beta two. Gamma three. Delta four.")], 32, 12);

        Assert.True(chunks.Count > 1);
        for (int i = 1; i < chunks.Count; i++)
        {
            string previous = chunks[i - 1].Text;
            string lastSentence = previous[(previous.LastIndexOf(". ", StringComparison.Ordinal) + 2)..];
            Assert.StartsWith(lastSentence, chunks[i].Text);
        }
    }

    [Fact]
    public void WithoutOverlapNothingIsRepeated()
    {
        List<Chunk> chunks = Chunker.Split("a.md", [Sec("T", "Alpha one. Beta two. Gamma three. Delta four.")], 32, 0);

        Assert.Equal("Alpha one. Beta two. Gamma three. Delta four.", string.Join(" ", chunks.Select(c => c.Text)));
    }

    [Fact]
    public void OverlapIsDroppedWhenItWouldNotLeaveRoomForTheNextSentence()
    {
        List<Chunk> chunks = Chunker.Split("a.md", [Sec("T", "Short one. A much longer second sentence here.")], 30, 20);

        Assert.Equal(new[] { "Short one.", "A much longer second sentence here." }, chunks.Select(c => c.Text).ToArray());
    }

    [Fact]
    public void ASingleSentenceLongerThanTheLimitStaysWhole()
    {
        string sentence = "This one sentence is much longer than the limit of the piece size.";

        Chunk only = Assert.Single(Chunker.Split("a.md", [Sec("T", sentence)], 20, 0));

        Assert.Equal(sentence, only.Text);
    }

    [Fact]
    public void NoSectionsGiveNoPieces() => Assert.Empty(Chunker.Split("a.md", [], 100, 10));
}
