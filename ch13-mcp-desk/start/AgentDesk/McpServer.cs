using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// A minimal MCP server for the tools of a <see cref="ToolBox"/>. It answers initialize, ping, tools/list and tools/call.
///
/// WHO IS ASKING is decided when the server starts: the <see cref="ToolContext"/> (tenant) is given to the constructor. A
/// tool call can carry arguments, but never an identity. That is how a server process stays tied to one customer.
/// </summary>
public sealed class McpServer(string name, ToolBox tools, ToolContext context)
{
    private bool _initialized;

    /// <summary>Reads lines until the input ends and writes the answers. Only messages go to the output; logs belong on stderr.</summary>
    public async Task ServeAsync(TextReader input, TextWriter output)
    {
        string? line;
        while ((line = await input.ReadLineAsync()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            string? answer = await HandleAsync(line);
            if (answer is null) continue;
            await output.WriteAsync(answer + "\n");
            await output.FlushAsync();
        }
    }

    /// <summary>One line in, one line out. Returns null when no answer is due (a notification).</summary>
    public async Task<string?> HandleAsync(string line)
    {
        RpcMessage m;
        try
        {
            m = JsonRpc.Parse(line);
        }
        catch (ArgumentException e)
        {
            return JsonRpc.Error("null", -32700, "Parse error: " + e.Message);
        }
        if (m.Id is null)
        {
            if (m.Method == "notifications/initialized") _initialized = true;
            return null;
        }
        if (m.Method is null) return null;
        string id = m.Id;
        switch (m.Method)
        {
            case "initialize":
                return JsonRpc.Result(id, "{\"protocolVersion\":" + JsonRpc.Quote(McpClient.ProtocolVersion)
                    + ",\"capabilities\":{\"tools\":{}},\"serverInfo\":{\"name\":" + JsonRpc.Quote(name) + ",\"version\":\"1.0.0\"}}");
            case "ping":
                return JsonRpc.Result(id, "{}");
            case "tools/list":
                return _initialized ? JsonRpc.Result(id, "{\"tools\":" + ToolList() + "}") : NotReady(id);
            case "tools/call":
                return _initialized ? await CallAsync(m) : NotReady(id);
            default:
                return JsonRpc.Error(id, -32601, "Method not found: " + m.Method);
        }
    }

    private static string NotReady(string id) => JsonRpc.Error(id, -32600, "The server is not initialized");

    private string ToolList()
    {
        var sb = new StringBuilder("[");
        bool first = true;
        foreach (string n in tools.Names())
        {
            ITool t = tools.Find(n)!;
            if (!first) sb.Append(',');
            first = false;
            string props = string.Join(",", t.Params.Select(p => JsonRpc.Quote(p) + ":{\"type\":\"string\"}"));
            string required = string.Join(",", t.Params.Select(JsonRpc.Quote));
            sb.Append("{\"name\":").Append(JsonRpc.Quote(t.Name))
                .Append(",\"description\":").Append(JsonRpc.Quote(t.Description))
                .Append(",\"inputSchema\":{\"type\":\"object\",\"properties\":{").Append(props)
                .Append("},\"required\":[").Append(required).Append("]}")
                .Append(",\"annotations\":{\"readOnlyHint\":").Append(t.NeedsApproval ? "false" : "true").Append("}}");
        }
        return sb.Append(']').ToString();
    }

    private async Task<string> CallAsync(RpcMessage m)
    {
        string id = m.Id!;
        if (m.Params is not { } p || !p.TryGetProperty("name", out JsonElement nameElement) || nameElement.ValueKind != JsonValueKind.String)
            return JsonRpc.Error(id, -32602, "tools/call needs a tool name");
        string toolName = nameElement.GetString()!;
        ITool? tool = tools.Find(toolName);
        if (tool is null) return JsonRpc.Error(id, -32602, "Unknown tool: " + toolName);

        var args = new Dictionary<string, string>();
        if (p.TryGetProperty("arguments", out JsonElement given) && given.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty prop in given.EnumerateObject()) args[prop.Name] = ArgumentText(prop.Value);
        }
        try
        {
            string text = await tool.RunAsync(args, context);
            return JsonRpc.Result(id, "{\"content\":[{\"type\":\"text\",\"text\":" + JsonRpc.Quote(text) + "}],\"isError\":false}");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return JsonRpc.Result(id, "{\"content\":[{\"type\":\"text\",\"text\":" + JsonRpc.Quote(e.Message) + "}],\"isError\":true}");
        }
    }

    private static string ArgumentText(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString()!,
        JsonValueKind.Number => v.TryGetInt64(out long l) ? l.ToString(CultureInfo.InvariantCulture) : v.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => "null",
        _ => v.GetRawText(),
    };
}
