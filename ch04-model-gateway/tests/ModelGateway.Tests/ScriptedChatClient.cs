using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace ModelGateway.Tests;

/// <summary>What one call to the fake model does.</summary>
public sealed record Step(
    Exception? Fail = null,            // throw this before sending anything
    string[]? Tokens = null,           // text to send, one token at a time
    Exception? FailAfterTokens = null, // throw this after the tokens
    TimeSpan? Delay = null);           // wait before answering (to test timeouts)

/// <summary>A fake model that follows a script, one step per call. The last step repeats.</summary>
public sealed class ScriptedChatClient(params Step[] script) : IChatClient
{
    private int _calls;
    public int Calls => _calls;

    private Step Next() => script[Math.Min(Interlocked.Increment(ref _calls) - 1, script.Length - 1)];

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Step step = Next();
        if (step.Delay is { } d) await Task.Delay(d, cancellationToken);
        if (step.Fail is not null) throw step.Fail;
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, string.Concat(step.Tokens ?? [])));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Step step = Next();
        if (step.Delay is { } d) await Task.Delay(d, cancellationToken);
        if (step.Fail is not null) throw step.Fail;
        foreach (string token in step.Tokens ?? [])
            yield return new ChatResponseUpdate(ChatRole.Assistant, token);
        if (step.FailAfterTokens is not null) throw step.FailAfterTokens;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}
