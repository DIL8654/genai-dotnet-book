namespace MeaningSearch;

/// <summary>
/// Every SQL statement in one place, so you can read them all at once.
/// The vector size is part of the table, so the schema is built from it.
/// </summary>
public static class Sql
{
    public static string Schema(int dimension) => $"""
        CREATE SCHEMA IF NOT EXISTS helpdesk;
        DROP TABLE IF EXISTS helpdesk.chunks;
        CREATE TABLE helpdesk.chunks (
            id          bigserial PRIMARY KEY,
            tenant      text    NOT NULL,
            source      text    NOT NULL,
            chunk_index int     NOT NULL,
            title       text    NOT NULL,
            body        text    NOT NULL,
            embedding   vector({dimension}) NOT NULL,
            UNIQUE (tenant, source, chunk_index)
        );
        CREATE INDEX chunks_embedding_idx ON helpdesk.chunks USING hnsw (embedding vector_cosine_ops);
        CREATE TABLE IF NOT EXISTS helpdesk.messages (
            id              bigserial PRIMARY KEY,
            tenant          text        NOT NULL,
            conversation_id text        NOT NULL,
            role            text        NOT NULL,
            body            text        NOT NULL,
            created_at      timestamptz NOT NULL DEFAULT now()
        );
        CREATE INDEX IF NOT EXISTS messages_conversation_idx ON helpdesk.messages (tenant, conversation_id, id);
        """;

    public const string UpsertChunk = """
        INSERT INTO helpdesk.chunks (tenant, source, chunk_index, title, body, embedding)
        VALUES ($1, $2, $3, $4, $5, $6::vector)
        ON CONFLICT (tenant, source, chunk_index)
        DO UPDATE SET title = EXCLUDED.title, body = EXCLUDED.body, embedding = EXCLUDED.embedding
        """;

    /// <summary>The tenant filter is in the same query as the ranking. It is never applied afterwards.</summary>
    public const string Search = """
        SELECT source, chunk_index, title, body, 1 - (embedding <=> $1::vector) AS score
        FROM helpdesk.chunks
        WHERE tenant = $2
        ORDER BY embedding <=> $1::vector
        LIMIT $3
        """;

    public const string CountChunks = "SELECT count(*) FROM helpdesk.chunks WHERE tenant = $1";

    public const string InsertMessage =
        "INSERT INTO helpdesk.messages (tenant, conversation_id, role, body) VALUES ($1, $2, $3, $4)";

    /// <summary>The newest N messages of one conversation, returned oldest first.</summary>
    public const string RecentMessages = """
        SELECT role, body FROM (
            SELECT id, role, body FROM helpdesk.messages
            WHERE tenant = $1 AND conversation_id = $2
            ORDER BY id DESC LIMIT $3
        ) newest ORDER BY id
        """;
}
