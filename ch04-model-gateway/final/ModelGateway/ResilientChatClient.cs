using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using Polly;
using Polly.Retry;

namespace ModelGateway;

/// <summary>How patient the gateway is.</summary>
public sealed class ResilienceOptions
{
    /// <summary>Tries after the first one. 3 means up to 4 attempts in all.</summary>
    public int MaxRetries { get; init; } = 3;

    /// <summary>First wait. It doubles each time, with a random amount added ("jitter").</summary>
    public TimeSpan BaseDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The longest one attempt may take to finish. Local models can be slow to load, so be generous.</summary>
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(90);

    /// <summary>The longest to wait for the first token of a streamed reply.</summary>
    public TimeSpan FirstTokenTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Called before each retry, so the caller can log it.</summary>
    public Action<string>? OnRetry { get; init; }
}

/// <summary>
/// Wraps any <see cref="IChatClient"/> and adds a timeout per attempt and retries with backoff.
/// Streaming is retried only until the first token arrives: after that, the user has already seen
/// text, and starting again would repeat it.
/// </summary>
public sealed class ResilientChatClient : DelegatingChatClient
{
    private readonly ResiliencePipeline _call;
    private readonly ResiliencePipeline _firstToken;

    public ResilientChatClient(IChatClient inner, ResilienceOptions options) : base(inner)
    {
        _call = Build(options, options.AttemptTimeout);
        _firstToken = Build(options, options.FirstTokenTimeout);
    }

    // Retry on the outside, timeout on the inside: each attempt gets its own timeout.
    private static ResiliencePipeline Build(ResilienceOptions o, TimeSpan timeout) =>
        new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<Exception>(TransientErrors.IsTransient),
                MaxRetryAttempts = o.MaxRetries,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = o.BaseDelay,
                OnRetry = args =>
                {
                    o.OnRetry?.Invoke(
                        $"retry {args.AttemptNumber + 1} in {args.RetryDelay.TotalMilliseconds:0} ms " +
                        $"after {args.Outcome.Exception?.GetType().Name}: {args.Outcome.Exception?.Message}");
                    return default;
                },
            })
            .AddTimeout(timeout)
            .Build();

    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList(); // read once, because a retry sends the same messages again
        return _call.ExecuteAsync(
            async ct => await InnerClient.GetResponseAsync(list, options, ct), cancellationToken).AsTask();
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        IAsyncEnumerator<ChatResponseUpdate>? stream = null;
        CancellationTokenSource? attempt = null;
        Task<bool>? pending = null;
        bool hasFirst = false;

        // Throw away a failed attempt. Cancel it first: an iterator that is still waiting cannot be disposed.
        async Task Abandon()
        {
            if (stream is null) return;
            attempt?.Cancel();
            try { if (pending is not null) await pending; } catch { /* it failed or was cancelled: expected */ }
            await stream.DisposeAsync();
            attempt?.Dispose();
            stream = null;
        }

        // Retry and timeout cover only "get the first token". A failed attempt is abandoned and started again.
        try
        {
            await _firstToken.ExecuteAsync(async ct =>
            {
                await Abandon();
                attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                stream = InnerClient.GetStreamingResponseAsync(list, options, attempt.Token)
                    .GetAsyncEnumerator(attempt.Token);
                pending = stream.MoveNextAsync().AsTask();
                hasFirst = await pending.WaitAsync(ct);
            }, cancellationToken);
        }
        catch
        {
            await Abandon();
            throw;
        }

        if (stream is null) yield break;
        try
        {
            if (!hasFirst) yield break;
            yield return stream.Current;
            // From here on, an error goes straight to the caller. No retry: the user has seen text.
            while (await stream.MoveNextAsync()) yield return stream.Current;
        }
        finally
        {
            await stream.DisposeAsync();
            attempt?.Dispose();
        }
    }
}
