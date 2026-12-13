namespace AnswerDesk.Tests;

public class IngestTests
{
    private const string Recipe = "toy;chars=200;overlap=0";
    private readonly IEmbedder _embedder = new ToyEmbedder();
    private readonly InMemoryVectorStore _store = new();

    private Task<IngestReport> Run(string tenant, params Doc[] docs) =>
        Ingest.RunAsync(tenant, docs, Recipe, 200, 0, _embedder, _store);

    private static Doc Md(string name, string text) => Loaders.FromText(name, text);

    [Fact]
    public async Task TheFirstRunAddsEveryDocument()
    {
        IngestReport report = await Run("acme", Md("a.md", "# A\n\nInvoice problem."), Md("b.md", "# B\n\nPassword reset."));

        Assert.Equal(new[] { "a.md", "b.md" }, report.Added.ToArray());
        Assert.Empty(report.Updated);
        Assert.Equal(2, await _store.CountAsync("acme"));
    }

    [Fact]
    public async Task RunningAgainWithNothingChangedDoesNothing()
    {
        Doc a = Md("a.md", "# A\n\nInvoice problem.");
        await Run("acme", a);

        IngestReport again = await Run("acme", a);

        Assert.Equal(new[] { "a.md" }, again.Unchanged.ToArray());
        Assert.Empty(again.Added);
        Assert.Empty(again.Updated);
        Assert.Equal(1, await _store.CountAsync("acme"));
    }

    [Fact]
    public async Task AChangedDocumentReplacesItsPiecesAndLeavesNoStaleOnes()
    {
        string longText = "# A\n\n" + string.Concat(Enumerable.Repeat("Invoice problem one. ", 30)) + "\n\n" + string.Concat(Enumerable.Repeat("Invoice problem two. ", 30));
        await Run("acme", Md("a.md", longText));
        int before = await _store.CountAsync("acme");

        IngestReport report = await Run("acme", Md("a.md", "# A\n\nShort now."));

        Assert.True(before > 1);
        Assert.Equal(new[] { "a.md" }, report.Updated.ToArray());
        Assert.Equal(1, await _store.CountAsync("acme"));
        List<Hit> hits = await _store.SearchAsync("acme", await _embedder.EmbedQueryAsync("invoice"), 10);
        Assert.Equal("Short now.", hits[0].Chunk.Text);
    }

    [Fact]
    public async Task ADocumentThatIsGoneIsRemoved()
    {
        await Run("acme", Md("a.md", "# A\n\nOne."), Md("b.md", "# B\n\nTwo."));

        IngestReport report = await Run("acme", Md("a.md", "# A\n\nOne."));

        Assert.Equal(new[] { "b.md" }, report.Removed.ToArray());
        Assert.Equal(new[] { "a.md" }, (await _store.SourcesAsync("acme")).ToArray());
        Assert.Equal(1, await _store.CountAsync("acme"));
    }

    [Fact]
    public async Task ANewRecipeIndexesEverythingAgain()
    {
        Doc a = Md("a.md", "# A\n\nOne.");
        await Run("acme", a);

        IngestReport report = await Ingest.RunAsync("acme", [a], "toy;chars=400;overlap=0", 400, 0, _embedder, _store);

        Assert.Equal(new[] { "a.md" }, report.Updated.ToArray());
    }

    private sealed class BrokenEmbedder(IEmbedder inner) : IEmbedder
    {
        public int Dimension => inner.Dimension;
        public Task<float[]> EmbedDocumentAsync(string text) => throw new InvalidOperationException("model is down");
        public Task<float[]> EmbedQueryAsync(string text) => inner.EmbedQueryAsync(text);
    }

    [Fact]
    public async Task IfTheModelFailsTheOldPiecesAreStillThere()
    {
        await Run("acme", Md("a.md", "# A\n\nOld text."));

        InvalidOperationException e = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Ingest.RunAsync("acme", [Md("a.md", "# A\n\nNew text.")], Recipe, 200, 0, new BrokenEmbedder(_embedder), _store));

        Assert.Contains("model is down", e.Message);
        List<Hit> hits = await _store.SearchAsync("acme", await _embedder.EmbedQueryAsync("text"), 5);
        Assert.Equal("Old text.", hits[0].Chunk.Text);
    }

    [Fact]
    public async Task TenantsAreIndexedSeparately()
    {
        await Run("acme", Md("a.md", "# A\n\nOne."));
        await Run("globex", Md("g.md", "# G\n\nTwo."), Md("h.md", "# H\n\nThree."));

        Assert.Equal(new[] { "a.md" }, (await _store.SourcesAsync("acme")).ToArray());
        Assert.Equal(new[] { "g.md", "h.md" }, (await _store.SourcesAsync("globex")).ToArray());
        await Run("acme");
        Assert.Equal(2, await _store.CountAsync("globex"));
    }

    [Fact]
    public async Task TheProductFilterKeepsThatProductAndGeneralPieces()
    {
        await Run("acme",
            Md("c.md", "---\nproduct: cloud\n---\n# C\n\nPassword reset by email."),
            Md("o.md", "---\nproduct: onprem\n---\n# O\n\nPassword reset by command."),
            Md("g.md", "---\nproduct: general\n---\n# G\n\nPassword rules for all."));
        float[] q = await _embedder.EmbedQueryAsync("password reset");

        static string[] Names(List<Hit> hits) => hits.Select(h => h.Chunk.Source).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "g.md", "o.md" }, Names(await _store.SearchAsync("acme", q, 10, "onprem")));
        Assert.Equal(new[] { "c.md", "g.md" }, Names(await _store.SearchAsync("acme", q, 10, "cloud")));
        Assert.Equal(3, (await _store.SearchAsync("acme", q, 10)).Count);
    }
}
