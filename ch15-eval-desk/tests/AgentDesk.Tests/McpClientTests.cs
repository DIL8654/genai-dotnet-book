namespace AgentDesk.Tests;

public class McpClientTests
{
    private const string InitOk = "{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{\"tools\":{}},\"serverInfo\":{\"name\":\"s\",\"version\":\"1\"}}";

    private readonly TicketBook _book = new([new TicketBook.Ticket("T-1001", "acme", "SSO login fails", "open")]);

    private McpClient LoopbackClient() => new(new LoopbackTransport(new McpServer("t",
        new ToolBox([Tools.LookupTicket(_book), Tools.CreateTicket(_book)]), new ToolContext("acme", "mcp"))), 1000);

    /// <summary>A server that answers initialize with one result and everything else with another.</summary>
    private static FakeTransport Scripted(string initResult, string otherResult) => new(line =>
    {
        RpcMessage m = JsonRpc.Parse(line);
        return m.IsNotification ? [] : [JsonRpc.Result(m.Id!, m.Method == "initialize" ? initResult : otherResult)];
    });

    [Fact]
    public async Task TheHandshakeSendsInitializeAndThenTheInitializedNotification()
    {
        FakeTransport t = Scripted(InitOk, "{}");

        await new McpClient(t, 1000).InitializeAsync();

        Assert.Equal(2, t.Sent.Count);
        Assert.Equal("initialize", FakeTransport.MethodOf(t.Sent[0]));
        Assert.Contains("\"protocolVersion\":\"2025-06-18\"", t.Sent[0]);
        Assert.Equal("notifications/initialized", FakeTransport.MethodOf(t.Sent[1]));
        Assert.Null(JsonRpc.Parse(t.Sent[1]).Id);
    }

    [Fact]
    public async Task ListToolsReadsNameDescriptionAndArgumentNames()
    {
        McpClient c = LoopbackClient();
        await c.InitializeAsync();

        List<RemoteToolInfo> tools = await c.ListToolsAsync();

        Assert.Equal(2, tools.Count);
        Assert.Equal("lookup_ticket", tools[0].Name);
        Assert.Contains("support ticket", tools[0].Description);
        Assert.Equal(new[] { "id" }, tools[0].Params);
        Assert.Equal(new[] { "subject" }, tools[1].Params);
    }

    [Fact]
    public async Task ListToolsFollowsTheCursorToTheNextPage()
    {
        var t = new FakeTransport(line =>
        {
            RpcMessage m = JsonRpc.Parse(line);
            if (m.IsNotification) return [];
            if (m.Method == "initialize") return [JsonRpc.Result(m.Id!, InitOk)];
            bool second = m.Params is { } p && p.TryGetProperty("cursor", out var c) && c.GetString() == "p2";
            return [JsonRpc.Result(m.Id!, second
                ? "{\"tools\":[{\"name\":\"b\",\"description\":\"B\",\"inputSchema\":{}}]}"
                : "{\"tools\":[{\"name\":\"a\",\"description\":\"A\",\"inputSchema\":{}}],\"nextCursor\":\"p2\"}")];
        });
        var c = new McpClient(t, 1000);
        await c.InitializeAsync();

        Assert.Equal(new[] { "a", "b" }, (await c.ListToolsAsync()).Select(x => x.Name).ToArray());
    }

    [Fact]
    public async Task AServerThatNeverStopsPagingIsStopped()
    {
        var c = new McpClient(Scripted(InitOk, "{\"tools\":[],\"nextCursor\":\"again\"}"), 1000);
        await c.InitializeAsync();

        var e = await Assert.ThrowsAsync<McpException>(() => c.ListToolsAsync());

        Assert.Contains("more than 10 pages", e.Message);
    }

    [Fact]
    public async Task CallToolReturnsTheTextAndTheErrorFlag()
    {
        McpClient c = LoopbackClient();
        await c.InitializeAsync();

        McpClient.CallResult ok = await c.CallToolAsync("lookup_ticket", new Dictionary<string, string> { ["id"] = "T-1001" });
        McpClient.CallResult failed = await c.CallToolAsync("lookup_ticket", new Dictionary<string, string>());

        Assert.Equal("T-1001: SSO login fails (status: open)", ok.Text);
        Assert.False(ok.IsError);
        Assert.True(failed.IsError);
        Assert.Contains("missing argument \"id\"", failed.Text);
    }

    [Fact]
    public async Task ContentThatIsNotTextIsLeftOut()
    {
        var c = new McpClient(Scripted(InitOk,
            "{\"content\":[{\"type\":\"text\",\"text\":\"hello\"},{\"type\":\"image\",\"data\":\"AAAA\",\"mimeType\":\"image/png\"}]}"), 1000);
        await c.InitializeAsync();

        Assert.Equal("hello\n[non-text content left out]", (await c.CallToolAsync("x", new Dictionary<string, string>())).Text);
    }

    [Fact]
    public async Task AServerThatDoesNotAnswerIsGivenUpOnAfterTheTimeout()
    {
        var c = new McpClient(FakeTransport.Silent(), 50);

        var e = await Assert.ThrowsAsync<McpException>(() => c.InitializeAsync());

        Assert.Contains("no answer to initialize", e.Message);
        Assert.Contains("50 ms", e.Message);
    }

    [Fact]
    public async Task AProtocolErrorBecomesAnException()
    {
        var t = new FakeTransport(line =>
        {
            RpcMessage m = JsonRpc.Parse(line);
            return m.IsNotification ? [] : [JsonRpc.Error(m.Id!, -32601, "Method not found: initialize")];
        });

        var e = await Assert.ThrowsAsync<McpException>(() => new McpClient(t, 1000).InitializeAsync());

        Assert.Contains("Method not found", e.Message);
        Assert.Contains("-32601", e.Message);
    }

    [Fact]
    public async Task AProtocolVersionWeDoNotKnowIsRefused()
    {
        var t = Scripted("{\"protocolVersion\":\"1999-01-01\",\"capabilities\":{\"tools\":{}}}", "{}");

        var e = await Assert.ThrowsAsync<McpException>(() => new McpClient(t, 1000).InitializeAsync());

        Assert.Contains("protocol version we do not support", e.Message);
        Assert.Contains("1999-01-01", e.Message);
    }

    [Fact]
    public async Task AServerWithoutTheToolsCapabilityIsRefused()
    {
        var t = Scripted("{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{}}", "{}");

        var e = await Assert.ThrowsAsync<McpException>(() => new McpClient(t, 1000).InitializeAsync());

        Assert.Contains("does not offer tools", e.Message);
    }

    [Fact]
    public async Task AnOlderKnownVersionIsAccepted()
    {
        await new McpClient(Scripted("{\"protocolVersion\":\"2025-03-26\",\"capabilities\":{\"tools\":{}}}", "{}"), 1000).InitializeAsync();
    }

    [Fact]
    public async Task MessagesForOtherThingsAreSkippedWhileWaitingForTheAnswer()
    {
        var t = new FakeTransport(line =>
        {
            RpcMessage m = JsonRpc.Parse(line);
            return m.IsNotification ? [] : [JsonRpc.Notification("notifications/message"), JsonRpc.Result("999", "{}"), JsonRpc.Result(m.Id!, InitOk)];
        });

        await new McpClient(t, 1000).InitializeAsync();
    }

    [Fact]
    public async Task ALineThatIsNotAMessageIsAnError()
    {
        var t = new FakeTransport(_ => ["Server starting..."]);

        var e = await Assert.ThrowsAsync<McpException>(() => new McpClient(t, 1000).InitializeAsync());

        Assert.Contains("not a message", e.Message);
    }

    [Fact]
    public async Task AResponseWithNeitherResultNorErrorIsAnError()
    {
        var t = new FakeTransport(_ => ["{\"jsonrpc\":\"2.0\",\"id\":1}"]);

        var e = await Assert.ThrowsAsync<McpException>(() => new McpClient(t, 1000).InitializeAsync());

        Assert.Contains("neither a result nor an error", e.Message);
    }
}
