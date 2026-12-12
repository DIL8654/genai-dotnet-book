
namespace MeaningSearch.Tests;

public class VectorsAndChunkerTests
{
    [Fact]
    public void CosineIsOneForTheSameDirectionWhateverTheLength() =>
        Assert.Equal(1.0, Vectors.Cosine([1, 2, 3], [2, 4, 6]), 10);

    [Fact]
    public void CosineIsZeroForUnrelatedAndMinusOneForOpposite()
    {
        Assert.Equal(0.0, Vectors.Cosine([1, 0], [0, 1]));
        Assert.Equal(-1.0, Vectors.Cosine([1, 0], [-1, 0]), 10);
    }

    [Fact]
    public void CosineOfAZeroVectorIsZeroNotAnError() => Assert.Equal(0.0, Vectors.Cosine([0, 0], [1, 1]));

    [Fact]
    public void VectorsOfDifferentSizesCannotBeCompared()
    {
        var e = Assert.Throws<ArgumentException>(() => Vectors.Cosine([1], [1, 2]));
        Assert.Contains("different sizes", e.Message);
    }

    [Fact]
    public void TheDatabaseLiteralUsesCommasAndDots() =>
        Assert.Equal("[0.5,-1,2.25]", Vectors.ToLiteral([0.5f, -1f, 2.25f]));

    [Fact]
    public void JoinsNeighbouringParagraphsUpToTheLimit()
    {
        // AAAA + BBBB = 10 chars fits in 11, adding CCCC does not.
        List<Chunk> chunks = Chunker.Split("doc", "# Title\n\nAAAA\n\nBBBB\n\nCCCC", 11);
        Assert.Equal(new[] { "AAAA\n\nBBBB", "CCCC" }, chunks.Select(c => c.Text));
        Assert.Equal(new[] { 0, 1 }, chunks.Select(c => c.Index));
    }

    [Fact]
    public void EveryPieceKeepsTheTitleAndEmbedsWithIt()
    {
        List<Chunk> chunks = Chunker.Split("doc", "# Reset a password\n\nOne.\n\nTwo.", 3);
        Assert.Equal(2, chunks.Count);
        Assert.All(chunks, c => Assert.Equal("Reset a password", c.Title));
        Assert.Equal("Reset a password\nTwo.", chunks[1].EmbeddingInput);
    }

    [Fact]
    public void AParagraphLongerThanTheLimitIsKeptWhole()
    {
        List<Chunk> chunks = Chunker.Split("doc", new string('x', 100), 10);
        Assert.Single(chunks);
        Assert.Equal(100, chunks[0].Text.Length);
    }

    [Fact]
    public void UsesTheSourceNameWhenThereIsNoHeadingAndHandlesEmptyText()
    {
        Assert.Equal("notes", Chunker.Split("notes", "Just text.", 100)[0].Title);
        Assert.Empty(Chunker.Split("empty", "  \n\n  ", 100));
    }
}
