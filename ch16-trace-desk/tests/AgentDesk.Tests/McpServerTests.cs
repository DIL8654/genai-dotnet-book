using System.Text.Json;

namespace AgentDesk.Tests;

public class McpServerTests
{
    private readonly TicketBook _book = new([
        new TicketBook.Ticket("T-1001", "acme", "SSO login fails with error SSO-102", "open"),
        new TicketBook.Ticket("T-2001", "globex", "Domain not verified", "open"),
    ]);

    private McpServer Server() =>
        new("test-tickets", new ToolBox([Tools.LookupTicket(_book), Tools.CreateTicket(_book)]), new ToolContext("acme", "mcp"));

    private static async Task<McpServer> Ready(McpServer s)
    {
        await s.HandleAsync(JsonRpc.Request(1, "initialize", "{}"));
        await s.HandleAsync(JsonRpc.Notification("notifications/initialized"));
        return s;
    }

    private static Task<string?> Call(McpServer s, string name, string argsJson) =>
        s.HandleAsync(JsonRpc.Request(9, "tools/call", "{\"name\":" + JsonRpc.Quote(name) + ",\"arguments\":" + argsJson + "}"));

    [Fact]
    public async Task InitializeAnswersWithTheVersionTheToolsCapabilityAndTheServerName()
    {
        RpcMessage r = JsonRpc.Parse((await Server().HandleAsync(JsonRpc.Request(1, "initialize", "{}")))!);

        Assert.Equal(McpClient.ProtocolVersion, r.Result!.Value.GetProperty("protocolVersion").GetString());
        Assert.True(r.Result.Value.GetProperty("capabilities").TryGetProperty("tools", out _));
        Assert.Equal("test-tickets", r.Result.Value.GetProperty("serverInfo").GetProperty("name").GetString());
    }

    [Fact]
    public async Task ToolsAreRefusedUntilTheClientHasSaidInitialized()
    {
        McpServer s = Server();
        await s.HandleAsync(JsonRpc.Request(1, "initialize", "{}"));

        RpcMessage r = JsonRpc.Parse((await s.HandleAsync(JsonRpc.Request(2, "tools/list", "{}")))!);

        Assert.Equal("The server is not initialized", r.Error!.Value.GetProperty("message").GetString());
        Assert.NotNull(JsonRpc.Parse((await Call(s, "lookup_ticket", "{\"id\":\"T-1001\"}"))!).Error);
    }

    [Fact]
    public async Task ToolsListHasNameDescriptionSchemaAndHint()
    {
        McpServer s = await Ready(Server());

        RpcMessage r = JsonRpc.Parse((await s.HandleAsync(JsonRpc.Request(2, "tools/list", "{}")))!);

        JsonElement tools = r.Result!.Value.GetProperty("tools");
        Assert.Equal(2, tools.GetArrayLength());
        Assert.Equal("lookup_ticket", tools[0].GetProperty("name").GetString());
        Assert.True(tools[0].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.False(tools[1].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.True(tools[0].GetProperty("inputSchema").GetProperty("properties").TryGetProperty("id", out _));
    }

    [Fact]
    public async Task AToolCallReturnsTextContent()
    {
        McpServer s = await Ready(Server());

        RpcMessage r = JsonRpc.Parse((await Call(s, "lookup_ticket", "{\"id\":\"T-1001\"}"))!);

        Assert.False(r.Result!.Value.GetProperty("isError").GetBoolean());
        Assert.Equal("T-1001: SSO login fails with error SSO-102 (status: open)",
            r.Result.Value.GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task TheTenantComesFromTheServerNotFromTheArguments()
    {
        McpServer s = await Ready(Server());

        RpcMessage r = JsonRpc.Parse((await Call(s, "lookup_ticket", "{\"id\":\"T-2001\",\"tenant\":\"globex\"}"))!);

        Assert.Equal("No ticket T-2001 for this customer.", r.Result!.Value.GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task AToolThatFailsIsAToolErrorInTheResultNotAProtocolError()
    {
        McpServer s = await Ready(Server());

        RpcMessage r = JsonRpc.Parse((await Call(s, "lookup_ticket", "{}"))!);

        Assert.Null(r.Error);
        Assert.True(r.Result!.Value.GetProperty("isError").GetBoolean());
        Assert.Contains("missing argument \"id\"", r.Result.Value.GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task AnUnknownToolIsAProtocolError()
    {
        McpServer s = await Ready(Server());

        RpcMessage r = JsonRpc.Parse((await Call(s, "nope", "{}"))!);

        Assert.Equal(-32602, r.Error!.Value.GetProperty("code").GetInt32());
        Assert.Equal("Unknown tool: nope", r.Error.Value.GetProperty("message").GetString());
    }

    [Fact]
    public async Task AnUnknownMethodIsMethodNotFound()
    {
        McpServer s = await Ready(Server());

        RpcMessage r = JsonRpc.Parse((await s.HandleAsync(JsonRpc.Request(5, "resources/list", "{}")))!);

        Assert.Equal(-32601, r.Error!.Value.GetProperty("code").GetInt32());
        Assert.Equal("Method not found: resources/list", r.Error.Value.GetProperty("message").GetString());
    }

    [Fact]
    public async Task PingGetsAnEmptyResult()
    {
        RpcMessage r = JsonRpc.Parse((await Server().HandleAsync(JsonRpc.Request(4, "ping", "{}")))!);

        Assert.Equal("4", r.Id);
        Assert.NotNull(r.Result);
    }

    [Fact]
    public async Task ANotificationGetsNoAnswer()
    {
        Assert.Null(await Server().HandleAsync(JsonRpc.Notification("notifications/initialized")));
    }

    [Fact]
    public async Task ALineThatIsNotJsonGetsAParseErrorWithANullId()
    {
        string line = (await Server().HandleAsync("hello"))!;

        RpcMessage r = JsonRpc.Parse(line);
        Assert.Equal(-32700, r.Error!.Value.GetProperty("code").GetInt32());
        Assert.Contains("\"id\":null", line);
    }

    [Fact]
    public async Task ServeReadsLinesAndWritesOneAnswerLinePerRequest()
    {
        string input = JsonRpc.Request(1, "initialize", "{}") + "\n\n" + JsonRpc.Notification("notifications/initialized") + "\n" + JsonRpc.Request(2, "ping", "{}") + "\n";
        var output = new StringWriter { NewLine = "\n" };

        await Server().ServeAsync(new StringReader(input), output);

        string[] lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Equal("1", JsonRpc.Parse(lines[0]).Id);
        Assert.Equal("2", JsonRpc.Parse(lines[1]).Id);
    }
}
