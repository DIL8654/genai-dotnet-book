namespace PromptPacker;

/// <summary>Who said a message. The same three roles every chat API uses.</summary>
public enum Role { System, User, Assistant }

/// <summary>One message in a conversation.</summary>
public sealed record Turn(Role Role, string Text);

/// <summary>A piece of reference material, such as a help article. Its text is untrusted.</summary>
public sealed record Doc(string Name, string Text);

/// <summary>One document that was considered, with what happened to it.</summary>
public sealed record PackedItem(string Name, int Tokens, bool Kept, string Reason);

/// <summary>The result of packing: the messages to send, and a record of every choice made.</summary>
public sealed record Packed(
    IReadOnlyList<Turn> Messages, IReadOnlyList<PackedItem> Docs, int HistoryKept, int HistoryTotal,
    int SystemTokens, int HistoryTokens, int ReferenceTokens, int Total, int MaxTokens, IReadOnlyList<string> Notes)
{
    /// <summary>Tokens used by the question and the framing words around the reference material.</summary>
    public int QuestionTokens => Total - SystemTokens - HistoryTokens - ReferenceTokens;
}

/// <summary>The parts that cannot be dropped (instructions and question) do not fit in the budget.</summary>
public sealed class ContextTooLargeException(int needed, int budget)
    : Exception($"The instructions and the question alone need {needed} tokens, but the budget is {budget}.");

/// <summary>
/// What the program remembers between calls: a short summary of old talk, and the recent turns word for word.
/// Only the customer's question and the answer are stored. The reference material is not, because it
/// would be sent again on every call and would never leave.
/// </summary>
public sealed record Conversation(string Summary, IReadOnlyList<Turn> Recent)
{
    public static Conversation Empty { get; } = new("", []);

    public Conversation Add(string question, string answer) =>
        new(Summary, [.. Recent, new Turn(Role.User, question), new Turn(Role.Assistant, answer)]);

    /// <summary>Tokens the conversation takes: the summary plus every recent turn.</summary>
    public int Tokens => PromptPacker.Tokens.Estimate(Summary) + PromptPacker.Tokens.Of(Recent);
}
