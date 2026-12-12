using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace BuildDoctor.Tests;

/// <summary>
/// A stand-in for a real model. It replays fixed text and records what it was sent,
/// so tests are free, fast and give the same result every time.
/// </summary>
public sealed class FakeChatClient(params string[] reply) : IChatClient
{
    public List<ChatMessage> Sent { get; } = [];
    public ChatOptions? LastOptions { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sent.AddRange(messages);
        LastOptions = options;
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, string.Concat(reply))));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Sent.AddRange(messages);
        LastOptions = options;
        foreach (string piece in reply)
        {
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, piece);
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}
