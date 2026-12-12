using Npgsql;

namespace MeaningSearch;

/// <summary>Vectors in PostgreSQL with the pgvector extension, and the saved conversation in a table next to them.</summary>
public sealed class PgStore(NpgsqlDataSource db) : IVectorStore, IConversationStore
{
    /// <summary>Creates the tables for vectors of the given size. This drops and recreates the chunks table.</summary>
    public async Task CreateSchemaAsync(int dimension)
    {
        await using NpgsqlCommand cmd = db.CreateCommand(Sql.Schema(dimension));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task UpsertAsync(string tenant, Chunk c, float[] vector)
    {
        await using NpgsqlCommand cmd = db.CreateCommand(Sql.UpsertChunk);
        cmd.Parameters.Add(new NpgsqlParameter { Value = tenant });
        cmd.Parameters.Add(new NpgsqlParameter { Value = c.Source });
        cmd.Parameters.Add(new NpgsqlParameter { Value = c.Index });
        cmd.Parameters.Add(new NpgsqlParameter { Value = c.Title });
        cmd.Parameters.Add(new NpgsqlParameter { Value = c.Text });
        cmd.Parameters.Add(new NpgsqlParameter { Value = Vectors.ToLiteral(vector) });
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<Hit>> SearchAsync(string tenant, float[] query, int k)
    {
        await using NpgsqlCommand cmd = db.CreateCommand(Sql.Search);
        cmd.Parameters.Add(new NpgsqlParameter { Value = Vectors.ToLiteral(query) });
        cmd.Parameters.Add(new NpgsqlParameter { Value = tenant });
        cmd.Parameters.Add(new NpgsqlParameter { Value = k });
        var hits = new List<Hit>();
        await using NpgsqlDataReader r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            hits.Add(new Hit(new Chunk(r.GetString(0), r.GetInt32(1), r.GetString(2), r.GetString(3)), r.GetDouble(4)));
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
