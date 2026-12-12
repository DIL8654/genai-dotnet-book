namespace MeaningSearch;

/// <summary>Reads articles, cuts them into pieces, embeds each piece, and stores it. Safe to run again: pieces are replaced.</summary>
public static class Indexer
{
    /// <param name="articles">Article name to markdown text. Returns how many pieces were stored.</param>
    public static async Task<int> IndexAsync(
        string tenant, IReadOnlyDictionary<string, string> articles, int maxChars, IEmbedder embedder, IVectorStore store)
    {
        int stored = 0;
        foreach ((string name, string text) in articles)
            foreach (Chunk c in Chunker.Split(name, text, maxChars))
            {
                await store.UpsertAsync(tenant, c, await embedder.EmbedDocumentAsync(c.EmbeddingInput));
                stored++;
            }
        return stored;
    }
}
