namespace IngestDesk;

/// <summary>Where vectors live. Every call names a tenant, so there is no way to search "everyone's" data by accident.</summary>
public interface IVectorStore
{
    /// <summary>The hash stored for this source the last time it was indexed, or null if it was never indexed.</summary>
    Task<string?> HashOfAsync(string tenant, string source);

    /// <summary>Replace ALL pieces of a source with these pieces, in one step: afterwards there are no old pieces left.</summary>
    Task ReplaceSourceAsync(string tenant, string source, string hash, IReadOnlyList<Piece> pieces);

    /// <summary>Remove a source and all its pieces.</summary>
    Task DeleteSourceAsync(string tenant, string source);

    /// <summary>The names of all indexed sources of this tenant.</summary>
    Task<List<string>> SourcesAsync(string tenant);

    /// <summary>
    /// The <paramref name="k"/> pieces of this tenant closest to the query, closest first. If <paramref name="product"/>
    /// is not null, only pieces for that product or for "general" are considered. Other tenants are never looked at.
    /// </summary>
    Task<List<Hit>> SearchAsync(string tenant, float[] query, int k, string? product = null);

    Task<int> CountAsync(string tenant);
}

/// <summary>The same behaviour as the database store, in a list. Tests use it.</summary>
public sealed class InMemoryVectorStore : IVectorStore
{
    private sealed record Row(string Tenant, Chunk Chunk, float[] Vector);

    private readonly List<Row> _rows = [];
    private readonly Dictionary<(string Tenant, string Source), string> _hashes = [];

    public Task<string?> HashOfAsync(string tenant, string source) =>
        Task.FromResult(_hashes.TryGetValue((tenant, source), out string? h) ? h : null);

    public Task ReplaceSourceAsync(string tenant, string source, string hash, IReadOnlyList<Piece> pieces)
    {
        _rows.RemoveAll(r => r.Tenant == tenant && r.Chunk.Source == source);
        foreach (Piece p in pieces) _rows.Add(new Row(tenant, p.Chunk, p.Vector));
        _hashes[(tenant, source)] = hash;
        return Task.CompletedTask;
    }

    public Task DeleteSourceAsync(string tenant, string source)
    {
        _rows.RemoveAll(r => r.Tenant == tenant && r.Chunk.Source == source);
        _hashes.Remove((tenant, source));
        return Task.CompletedTask;
    }

    public Task<List<string>> SourcesAsync(string tenant) =>
        Task.FromResult(_hashes.Keys.Where(k => k.Tenant == tenant).Select(k => k.Source).Order(StringComparer.Ordinal).ToList());

    public Task<List<Hit>> SearchAsync(string tenant, float[] query, int k, string? product = null) =>
        Task.FromResult(_rows
            .Where(r => r.Tenant == tenant)
            .Where(r => product is null || r.Chunk.Product == product || r.Chunk.Product == "general")
            .Select(r => new Hit(r.Chunk, Vectors.Cosine(query, r.Vector)))
            .OrderByDescending(h => h.Score)
            .Take(k)
            .ToList());

    public Task<int> CountAsync(string tenant) => Task.FromResult(_rows.Count(r => r.Tenant == tenant));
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
