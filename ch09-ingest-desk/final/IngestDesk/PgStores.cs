using Npgsql;

namespace IngestDesk;

/// <summary>Vectors in PostgreSQL with the pgvector extension, and the saved conversation in a table next to them.</summary>
public sealed class PgStore(NpgsqlDataSource db) : IVectorStore, IConversationStore
{
    /// <summary>Creates the tables for vectors of the given size. This drops and recreates the chunks and sources tables.</summary>
    public async Task CreateSchemaAsync(int dimension)
    {
        await using NpgsqlCommand cmd = db.CreateCommand(Sql.Schema(dimension));
        await cmd.ExecuteNonQueryAsync();
    }

    private static NpgsqlCommand Command(NpgsqlConnection conn, NpgsqlTransaction? tx, string sql, params object?[] values)
    {
        var cmd = new NpgsqlCommand(sql, conn, tx);
        foreach (object? v in values) cmd.Parameters.Add(new NpgsqlParameter { Value = v ?? DBNull.Value });
        return cmd;
    }

    public async Task<string?> HashOfAsync(string tenant, string source)
    {
        await using NpgsqlCommand cmd = db.CreateCommand(Sql.SourceHash);
        cmd.Parameters.Add(new NpgsqlParameter { Value = tenant });
        cmd.Parameters.Add(new NpgsqlParameter { Value = source });
        return await cmd.ExecuteScalarAsync() as string;
    }

    public async Task ReplaceSourceAsync(string tenant, string source, string hash, IReadOnlyList<Piece> pieces)
    {
        // One transaction: either the new pieces replace the old ones, or nothing changes.
        await using NpgsqlConnection conn = await db.OpenConnectionAsync();
        await using NpgsqlTransaction tx = await conn.BeginTransactionAsync();
        await using (NpgsqlCommand del = Command(conn, tx, Sql.DeleteSourceChunks, tenant, source))
            await del.ExecuteNonQueryAsync();
        foreach (Piece p in pieces)
        {
            Chunk c = p.Chunk;
            await using NpgsqlCommand ins = Command(conn, tx, Sql.InsertChunk, tenant, source, c.Index, c.Title, c.Text,
                c.Product, Vectors.ToLiteral(p.Vector));
            await ins.ExecuteNonQueryAsync();
        }
        await using (NpgsqlCommand up = Command(conn, tx, Sql.UpsertSource, tenant, source, hash, pieces.Count))
            await up.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    public async Task DeleteSourceAsync(string tenant, string source)
    {
        await using NpgsqlConnection conn = await db.OpenConnectionAsync();
        await using NpgsqlTransaction tx = await conn.BeginTransactionAsync();
        await using (NpgsqlCommand a = Command(conn, tx, Sql.DeleteSourceChunks, tenant, source)) await a.ExecuteNonQueryAsync();
        await using (NpgsqlCommand b = Command(conn, tx, Sql.DeleteSource, tenant, source)) await b.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    public async Task<List<string>> SourcesAsync(string tenant)
    {
        await using NpgsqlCommand cmd = db.CreateCommand(Sql.ListSources);
        cmd.Parameters.Add(new NpgsqlParameter { Value = tenant });
        var names = new List<string>();
        await using NpgsqlDataReader r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) names.Add(r.GetString(0));
        return names;
    }

    public async Task<List<Hit>> SearchAsync(string tenant, float[] query, int k, string? product = null)
    {
        await using NpgsqlCommand cmd = db.CreateCommand(Sql.Search);
        cmd.Parameters.Add(new NpgsqlParameter { Value = Vectors.ToLiteral(query) });
        cmd.Parameters.Add(new NpgsqlParameter { Value = tenant });
        cmd.Parameters.Add(new NpgsqlParameter { Value = (object?)product ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter { Value = k });
        var hits = new List<Hit>();
        await using NpgsqlDataReader r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            hits.Add(new Hit(new Chunk(r.GetString(0), r.GetInt32(1), r.GetString(2), r.GetString(3), r.GetString(4)), r.GetDouble(5)));
        return hits;
    }

    public async Task<int> CountAsync(string tenant)
    {
        await using NpgsqlCommand cmd = db.CreateCommand(Sql.CountChunks);
        cmd.Parameters.Add(new NpgsqlParameter { Value = tenant });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    public async Task AppendAsync(string tenant, string conversationId, Role role, string text)
    {
        await using NpgsqlCommand cmd = db.CreateCommand(Sql.InsertMessage);
        cmd.Parameters.Add(new NpgsqlParameter { Value = tenant });
        cmd.Parameters.Add(new NpgsqlParameter { Value = conversationId });
        cmd.Parameters.Add(new NpgsqlParameter { Value = role.ToString().ToUpperInvariant() });
        cmd.Parameters.Add(new NpgsqlParameter { Value = text });
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<Turn>> RecentAsync(string tenant, string conversationId, int limit)
    {
        await using NpgsqlCommand cmd = db.CreateCommand(Sql.RecentMessages);
        cmd.Parameters.Add(new NpgsqlParameter { Value = tenant });
        cmd.Parameters.Add(new NpgsqlParameter { Value = conversationId });
        cmd.Parameters.Add(new NpgsqlParameter { Value = limit });
        var turns = new List<Turn>();
        await using NpgsqlDataReader r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            turns.Add(new Turn(Enum.Parse<Role>(r.GetString(0), ignoreCase: true), r.GetString(1)));
        return turns;
    }
}
