using System.Net;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace ModelGateway;

/// <summary>
/// A client that fails on purpose: the first <c>failFirst</c> calls throw "503 Service Unavailable",
/// then it passes calls through. Used by the <c>--chaos</c> option and by tests, so you can watch
/// retries work without waiting for a real outage.
/// </summary>
public sealed class FlakyChatClient(IChatClient inner, int failFirst) : DelegatingChatClient(inner)
{
    private int _calls;

    private void MaybeFail()
    {
        if (Interlocked.Increment(ref _calls) <= failFirst)
            throw new HttpRequestException("503 Service Unavailable (chaos)", null, HttpStatusCode.ServiceUnavailable);
    }

    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        MaybeFail();
        return base.GetResponseAsync(messages, options, cancellationToken);
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        MaybeFail();
        await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
            yield return update;
    }
}
