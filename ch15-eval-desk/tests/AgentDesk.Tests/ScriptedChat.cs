namespace AgentDesk.Tests;

/// <summary>A chat model that follows a script. When the script runs out it repeats the last reply. It records what it was sent.</summary>
internal sealed class ScriptedChat(int failAt, params string[] replies) : IChat
{
    public List<IReadOnlyList<Turn>> Sent { get; } = [];

    public ScriptedChat(params string[] lines) : this(-1, lines) { }

    public Task<string> CompleteAsync(IReadOnlyList<Turn> messages)
    {
        Sent.Add(messages);
        int call = Sent.Count - 1;
        if (call == failAt) throw new InvalidOperationException("connection refused");
        return Task.FromResult(replies[Math.Min(call, replies.Length - 1)]);
    }
}
