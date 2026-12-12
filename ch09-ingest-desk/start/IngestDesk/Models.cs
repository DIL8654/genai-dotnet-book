namespace IngestDesk;

/// <summary>Who said a message.</summary>
public enum Role { System, User, Assistant }

/// <summary>One message in a conversation.</summary>
public sealed record Turn(Role Role, string Text);

/// <summary>
/// A piece of a document: small enough to be about one thing. The title (the heading path) stays with every piece.
/// The product says which product the piece is about, or "general" when it applies to all of them.
/// </summary>
public sealed record Chunk(string Source, int Index, string Title, string Text, string Product)
{
    /// <summary>What gets embedded: the title and the text together, so a piece never loses what it is about.</summary>
    public string EmbeddingInput => Title + "\n" + Text;
}

/// <summary>One logical part of a document, found by a loader: a heading with its text, or one FAQ record.</summary>
public sealed record Section(string Title, string Text, string Product);

/// <summary>A document after loading: its name, a hash of its content, and its sections.</summary>
public sealed record Doc(string Source, string ContentHash, List<Section> Sections);

/// <summary>A chunk together with its embedding vector, ready to be stored.</summary>
public sealed record Piece(Chunk Chunk, float[] Vector);

/// <summary>A search result: the piece, and how close it is to the question (cosine similarity, higher is closer).</summary>
public sealed record Hit(Chunk Chunk, double Score);
