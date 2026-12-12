using Microsoft.Extensions.AI;

namespace CostMeter;

/// <summary>A pretend model with fixed token counts, so you can watch a budget stop without Ollama or a bill.</summary>
public sealed class SimulatedChatClient(long input, long output) : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "(simulated answer)"))
        {
            Usage = new UsageDetails { InputTokenCount = input, OutputTokenCount = output },
        });

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Cost Meter does not stream.");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}
