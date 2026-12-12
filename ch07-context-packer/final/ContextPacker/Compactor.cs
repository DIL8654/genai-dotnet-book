using Microsoft.Extensions.AI;

namespace PromptPacker;

/// <summary>The only thing the program needs from a model: messages in, text out.</summary>
public interface IChat
{
    Task<string> CompleteAsync(IReadOnlyList<Turn> messages, CancellationToken cancellationToken = default);
}

/// <summary>The adapter to Microsoft.Extensions.AI: our turns in, <see cref="ChatMessage"/>s out.</summary>
public sealed class ChatClientAdapter(IChatClient client) : IChat
{
    public async Task<string> CompleteAsync(IReadOnlyList<Turn> messages, CancellationToken cancellationToken = default)
    {
        List<ChatMessage> converted = messages
            .Select(t => new ChatMessage(t.Role switch
            {
                Role.System => ChatRole.System,
                Role.User => ChatRole.User,
                _ => ChatRole.Assistant,
            }, t.Text))
            .ToList();
        ChatResponse response = await client.GetResponseAsync(converted, cancellationToken: cancellationToken);
        return response.Text;
    }
}

/// <summary>Turns older turns into a few lines. The real one asks a model. Tests use a fake.</summary>
public interface ISummarizer
{
    Task<string> SummarizeAsync(string previousSummary, IReadOnlyList<Turn> older, CancellationToken cancellationToken = default);
}

/// <summary>Summarises with a model. The summary is model output built from customer text, so treat it as untrusted too.</summary>
public sealed class ModelSummarizer(IChat chat) : ISummarizer
{
    internal const string Prompt = "You summarise support conversations in at most 80 words. "
        + "Keep names, numbers, decisions and open questions. Add nothing new. Write only the summary.";

    public async Task<string> SummarizeAsync(string previousSummary, IReadOnlyList<Turn> older, CancellationToken cancellationToken = default)
    {
        var sb = new System.Text.StringBuilder();
        if (!string.IsNullOrWhiteSpace(previousSummary)) sb.Append("Earlier summary:\n").Append(previousSummary).Append("\n\n");
        sb.Append("New messages:\n");
        foreach (Turn t in older) sb.Append(t.Role == Role.User ? "Customer: " : "Assistant: ").Append(t.Text).Append('\n');
        string reply = await chat.CompleteAsync([new Turn(Role.System, Prompt), new Turn(Role.User, sb.ToString())], cancellationToken);
        return reply.Trim();
    }
}

/// <summary>Keeps a long conversation inside a budget by summarising its oldest part.</summary>
public static class Compactor
{
    /// <param name="Summarised">True if older turns were folded into the summary.</param>
    /// <param name="Failed">True if the summary step threw.</param>
    public sealed record Result(Conversation Conversation, bool Summarised, bool Failed);

    /// <summary>
    /// If the conversation fits in <paramref name="budget"/> tokens, return it unchanged. Otherwise keep the newest turns
    /// that fit in half the budget, and fold everything older into the summary. If the summarizer fails, the
    /// old turns are dropped and the previous summary stays. That loses detail, but the call can still go on.
    /// </summary>
    public static async Task<Result> CompactAsync(Conversation c, int budget, ISummarizer summarizer, CancellationToken cancellationToken = default)
    {
        if (c.Tokens <= budget) return new Result(c, false, false);

        List<Turn> keep = HistoryWindow.Trim(c.Recent, budget / 2);
        List<Turn> older = c.Recent.Take(c.Recent.Count - keep.Count).ToList();
        if (older.Count == 0) return new Result(c, false, false);

        try
        {
            string summary = await summarizer.SummarizeAsync(c.Summary, older, cancellationToken);
            return new Result(new Conversation(summary, keep), true, false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new Result(new Conversation(c.Summary, keep), false, true);
        }
    }
}
