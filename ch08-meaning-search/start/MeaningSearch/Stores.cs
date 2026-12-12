namespace MeaningSearch;

/// <summary>Where vectors live. Every call names a tenant, so there is no way to search "everyone's" data by accident.</summary>
public interface IVectorStore
{
    /// <summary>Add a piece, or replace the piece with the same source and index.</summary>
    Task UpsertAsync(string tenant, Chunk chunk, float[] vector);

    /// <summary>The <paramref name="k"/> pieces of this tenant closest to the query, closest first. Other tenants are never looked at.</summary>
    Task<List<Hit>> SearchAsync(string tenant, float[] query, int k);

    Task<int> CountAsync(string tenant);
}

/// <summary>The same behaviour as the database store, in a list. Tests and the `compare` command use it.</summary>
public sealed class InMemoryVectorStore : IVectorStore
{
    private sealed record Row(string Tenant, Chunk Chunk, float[] Vector);

    private readonly List<Row> _rows = [];

    public Task UpsertAsync(string tenant, Chunk chunk, float[] vector)
    {
        _rows.RemoveAll(r => r.Tenant == tenant && r.Chunk.Source == chunk.Source && r.Chunk.Index == chunk.Index);
        _rows.Add(new Row(tenant, chunk, vector));
        return Task.CompletedTask;
    }

    public Task<List<Hit>> SearchAsync(string tenant, float[] query, int k) => Task.FromResult(Search(tenant, query, k));

    public Task<int> CountAsync(string tenant) => Task.FromResult(_rows.Count(r => r.Tenant == tenant));

    /// <summary>
    /// The lab. Rules: look only at rows of this tenant (filter FIRST), score each row with
    /// <see cref="Vectors.Cosine"/>, sort best first, and return at most <paramref name="k"/> hits.
    /// </summary>
    public List<Hit> Search(string tenant, float[] query, int k)
    {
        // LAB: write this (book section 8.10).
        //   1. Keep only the rows whose Tenant equals the tenant asked for.
        //   2. Make a Hit for each row: new Hit(row.Chunk, Vectors.Cosine(query, row.Vector)).
        //   3. Sort by Score, highest first, and keep the first k.
        return [];
    }
}

/// <summary>Saves a conversation, so it survives a restart and can be read by any server. Always scoped to a tenant.</summary>
public interface IConversationStore
{
    Task AppendAsync(string tenant, string conversationId, Role role, string text);

    /// <summary>The newest <paramref name="limit"/> turns of one conversation, oldest first.</summary>
    Task<List<Turn>> RecentAsync(string tenant, string conversationId, int limit);
}

/// <summary>The same behaviour as the database store, in a list.</summary>
public sealed class InMemoryConversationStore : IConversationStore
{
    private readonly List<(string Tenant, string Conversation, Turn Turn)> _rows = [];

    public Task AppendAsync(string tenant, string conversationId, Role role, string text)
    {
        _rows.Add((tenant, conversationId, new Turn(role, text)));
        return Task.CompletedTask;
    }

    public Task<List<Turn>> RecentAsync(string tenant, string conversationId, int limit)
    {
        List<Turn> all = _rows.Where(r => r.Tenant == tenant && r.Conversation == conversationId).Select(r => r.Turn).ToList();
        return Task.FromResult(all.Skip(Math.Max(0, all.Count - limit)).ToList());
    }
}
