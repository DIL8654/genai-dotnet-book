using Microsoft.Extensions.AI;

namespace TriageDesk.Tests;

/// <summary>
/// A stand-in for a real model. It gives one scripted response per call, in order
/// (the last one repeats), and records the messages of every call.
/// </summary>
public sealed class ScriptedChatClient(params ChatMessage[] script) : IChatClient
{
    public List<List<ChatMessage>> Calls { get; } = [];
    public ChatOptions? LastOptions { get; private set; }

    public static ScriptedChatClient Text(params string[] replies) =>
        new(replies.Select(r => new ChatMessage(ChatRole.Assistant, r)).ToArray());

    public static ChatMessage ToolCall(string id, string tool, string customerId) =>
        new(ChatRole.Assistant, [new FunctionCallContent(id, tool, new Dictionary<string, object?> { ["customerId"] = customerId })]);

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        int index = Math.Min(Calls.Count, script.Length - 1);
        Calls.Add(messages.ToList());
        LastOptions = options;
        return Task.FromResult(new ChatResponse(script[index]));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Triage Desk does not stream.");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}
