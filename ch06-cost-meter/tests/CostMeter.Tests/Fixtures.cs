using Microsoft.Extensions.AI;

namespace CostMeter.Tests;

/// <summary>Small helpers so each test reads in one line.</summary>
internal static class Fixtures
{
    public static readonly Price Small = new(0.15m, 0.60m);
    public static readonly DateTimeOffset Noon = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    public static TimeProvider ClockAt(DateTimeOffset at) => new FixedTime(at);

    public static Entry Entry(string tenant, DateTimeOffset at, decimal cost) =>
        new(at, tenant, "r1", "example-small", 100, 50, cost);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

/// <summary>A model whose replies, and token counts (or none), the test decides. Counts its calls.</summary>
internal sealed class ScriptedClient(string text, long? input, long? output) : IChatClient
{
    public int Calls { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Calls++;
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, text));
        if (input is not null || output is not null)
        {
            response.Usage = new UsageDetails { InputTokenCount = input, OutputTokenCount = output };
        }
        return Task.FromResult(response);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}
