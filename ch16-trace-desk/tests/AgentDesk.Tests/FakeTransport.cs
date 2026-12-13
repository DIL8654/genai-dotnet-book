namespace AgentDesk.Tests;

/// <summary>A transport for tests: every line the client sends is given to a function, which returns the lines the "server" answers with.</summary>
internal sealed class FakeTransport(Func<string, IEnumerable<string>> server) : IMcpTransport
{
    private readonly Queue<string> _inbox = new();

    public List<string> Sent { get; } = [];

    /// <summary>A server that never answers.</summary>
    public static FakeTransport Silent() => new(_ => []);

    public static string? MethodOf(string line) => JsonRpc.Parse(line).Method;

    public Task SendAsync(string line)
    {
        Sent.Add(line);
        foreach (string answer in server(line)) _inbox.Enqueue(answer);
        return Task.CompletedTask;
    }

    public Task<string?> ReceiveAsync(int timeoutMs) => Task.FromResult<string?>(_inbox.Count > 0 ? _inbox.Dequeue() : null);

    public void Dispose()
    {
    }
}
