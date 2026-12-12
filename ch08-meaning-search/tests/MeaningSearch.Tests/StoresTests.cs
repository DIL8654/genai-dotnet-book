namespace MeaningSearch.Tests;

public class StoresTests
{
    private static Chunk Piece(string source, int index) => new(source, index, source, "text of " + source);

    [Fact]
    public async Task ReturnsTheClosestPiecesFirstAndNoMoreThanK()
    {
        var store = new InMemoryVectorStore();
        await store.UpsertAsync("acme", Piece("far", 0), [0, 1]);
        await store.UpsertAsync("acme", Piece("near", 0), [1, 0.1f]);
        await store.UpsertAsync("acme", Piece("middle", 0), [1, 1]);

        List<Hit> hits = await store.SearchAsync("acme", [1, 0], 2);

        Assert.Equal(new[] { "near", "middle" }, hits.Select(h => h.Chunk.Source));
        Assert.True(hits[0].Score > hits[1].Score);
    }

    [Fact]
    public async Task NeverReturnsAnotherTenantsPiecesEvenWhenTheyAreTheBestMatch()
    {
        var store = new InMemoryVectorStore();
        await store.UpsertAsync("globex", Piece("globex-secret", 0), [1, 0]);
        await store.UpsertAsync("acme", Piece("acme-article", 0), [0, 1]);

        Assert.Equal(new[] { "acme-article" }, (await store.SearchAsync("acme", [1, 0], 5)).Select(h => h.Chunk.Source));
        Assert.Empty(await store.SearchAsync("nobody", [1, 0], 5));
    }

    [Fact]
    public async Task UpsertReplacesThePieceWithTheSameSourceAndIndex()
    {
        var store = new InMemoryVectorStore();
        await store.UpsertAsync("acme", Piece("a", 0), [1, 0]);
        await store.UpsertAsync("acme", Piece("a", 0), [0, 1]);
        await store.UpsertAsync("acme", Piece("a", 1), [1, 1]);

        Assert.Equal(2, await store.CountAsync("acme"));
        Assert.Equal(0, (await store.SearchAsync("acme", [0, 1], 1))[0].Chunk.Index);
    }

    [Fact]
    public async Task TheConversationStoreReturnsTheNewestTurnsOldestFirst()
    {
        var store = new InMemoryConversationStore();
        await store.AppendAsync("acme", "c1", Role.User, "one");
        await store.AppendAsync("acme", "c1", Role.Assistant, "two");
        await store.AppendAsync("acme", "c1", Role.User, "three");

        Assert.Equal(new[] { new Turn(Role.Assistant, "two"), new Turn(Role.User, "three") }, await store.RecentAsync("acme", "c1", 2));
        Assert.Equal(3, (await store.RecentAsync("acme", "c1", 10)).Count);
    }

    [Fact]
    public async Task ConversationsAndTenantsAreKeptApart()
    {
        var store = new InMemoryConversationStore();
        await store.AppendAsync("acme", "c1", Role.User, "acme c1");
        await store.AppendAsync("acme", "c2", Role.User, "acme c2");
        await store.AppendAsync("globex", "c1", Role.User, "globex c1");

        Assert.Equal(new[] { new Turn(Role.User, "acme c1") }, await store.RecentAsync("acme", "c1", 10));
        Assert.Empty(await store.RecentAsync("globex", "c2", 10));
    }

    [Fact]
    public async Task TheIndexerStoresEveryPieceAndCanRunAgainWithoutDuplicates()
    {
        var store = new InMemoryVectorStore();
        var articles = new Dictionary<string, string> { ["a"] = "# A\n\nOne.\n\nTwo.", ["b"] = "# B\n\nOnly." };

        Assert.Equal(3, await Indexer.IndexAsync("acme", articles, 4, new ToyEmbedder(), store));
        await Indexer.IndexAsync("acme", articles, 4, new ToyEmbedder(), store);
        Assert.Equal(3, await store.CountAsync("acme"));
    }
}
