namespace MeaningSearch;

/// <summary>Who said a message.</summary>
public enum Role { System, User, Assistant }

/// <summary>One message in a conversation.</summary>
public sealed record Turn(Role Role, string Text);

/// <summary>A piece of an article: small enough to be about one thing. The title stays with every piece.</summary>
public sealed record Chunk(string Source, int Index, string Title, string Text)
{
    /// <summary>What gets embedded: the title and the text together, so a piece never loses what it is about.</summary>
    public string EmbeddingInput => Title + "\n" + Text;
}

/// <summary>A search result: the piece, and how close it is to the question (cosine similarity, higher is closer).</summary>
public sealed record Hit(Chunk Chunk, double Score);
