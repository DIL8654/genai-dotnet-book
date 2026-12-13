using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace AgentDesk;

/// <summary>A tool as a server describes it in tools/list. All of it is text from outside: name, description and argument names.</summary>
public sealed record RemoteToolInfo(string Name, string Description, IReadOnlyList<string> Params);

/// <summary>
/// The client side of MCP, as much as this chapter needs: the handshake, tools/list and tools/call.
/// Every wait has a timeout. Every answer is checked before it is used. Nothing here trusts the server.
/// </summary>
public sealed class McpClient(IMcpTransport transport, int timeoutMs) : IDisposable
{
    public const string ProtocolVersion = "2025-06-18";
    private static readonly HashSet<string> Supported = new() { "2025-06-18", "2025-03-26" };
    private const int MaxPages = 10;

    /// <summary>What a tool call gave back: the text, and whether the server says it failed (a tool error, not a protocol error).</summary>
    public sealed record CallResult(string Text, bool IsError);

    private long _nextId;

    /// <summary>initialize, then the notification "initialized". Checks that the server speaks a version we know.</summary>
    public async Task InitializeAsync()
    {
        JsonElement result = await CallAsync("initialize", "{\"protocolVersion\":" + JsonRpc.Quote(ProtocolVersion)
            + ",\"capabilities\":{},\"clientInfo\":{\"name\":\"helpdesk-copilot\",\"version\":\"1.0.0\"}}");
        string? version = result.TryGetProperty("protocolVersion", out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        if (version is null || !Supported.Contains(version))
            throw new McpException("the MCP server uses a protocol version we do not support: " + (version ?? "null"));
        if (!result.TryGetProperty("capabilities", out JsonElement caps) || caps.ValueKind != JsonValueKind.Object || !caps.TryGetProperty("tools", out _))
            throw new McpException("the MCP server does not offer tools");
        await transport.SendAsync(JsonRpc.Notification("notifications/initialized"));
    }

    public async Task<List<RemoteToolInfo>> ListToolsAsync()
    {
        var tools = new List<RemoteToolInfo>();
        string? cursor = null;
        for (int page = 0; page < MaxPages; page++)
        {
            JsonElement result = await CallAsync("tools/list", cursor is null ? "{}" : "{\"cursor\":" + JsonRpc.Quote(cursor) + "}");
            if (!result.TryGetProperty("tools", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
                throw new McpException("tools/list gave no list of tools");
            foreach (JsonElement t in list.EnumerateArray())
            {
                if (t.ValueKind != JsonValueKind.Object || !t.TryGetProperty("name", out JsonElement n) || n.ValueKind != JsonValueKind.String) continue;
                string description = t.TryGetProperty("description", out JsonElement d) && d.ValueKind == JsonValueKind.String ? d.GetString()! : "";
                tools.Add(new RemoteToolInfo(n.GetString()!, description, ParamNames(t)));
            }
            if (!result.TryGetProperty("nextCursor", out JsonElement next) || next.ValueKind != JsonValueKind.String || next.GetString() is not { Length: > 0 } c)
                return tools;
            cursor = c;
        }
        throw new McpException($"tools/list has more than {MaxPages} pages");
    }

    public async Task<CallResult> CallToolAsync(string name, IReadOnlyDictionary<string, string> args)
    {
        JsonElement result = await CallAsync("tools/call", "{\"name\":" + JsonRpc.Quote(name) + ",\"arguments\":" + JsonRpc.StringObject(args) + "}");
        bool isError = result.TryGetProperty("isError", out JsonElement e) && e.ValueKind == JsonValueKind.True;
        var text = new StringBuilder();
        if (result.TryGetProperty("content", out JsonElement content) && content.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in content.EnumerateArray())
            {
                if (text.Length > 0) text.Append('\n');
                if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("type", out JsonElement type) && type.GetString() == "text"
                    && item.TryGetProperty("text", out JsonElement t) && t.ValueKind == JsonValueKind.String)
                    text.Append(t.GetString());
                else
                    text.Append("[non-text content left out]");
            }
        }
        return new CallResult(text.ToString(), isError);
    }

    public void Dispose() => transport.Dispose();

    private static List<string> ParamNames(JsonElement tool)
    {
        var names = new List<string>();
        if (tool.TryGetProperty("inputSchema", out JsonElement schema) && schema.ValueKind == JsonValueKind.Object
            && schema.TryGetProperty("properties", out JsonElement props) && props.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty p in props.EnumerateObject()) names.Add(p.Name);
        }
        return names;
    }

    /// <summary>Sends a request and waits for the answer with the same id. Lines for other things are skipped.</summary>
    private async Task<JsonElement> CallAsync(string method, string paramsJson)
    {
        long id = ++_nextId;
        await transport.SendAsync(JsonRpc.Request(id, method, paramsJson));
        var clock = Stopwatch.StartNew();
        while (true)
        {
            long left = timeoutMs - clock.ElapsedMilliseconds;
            string? line = left <= 0 ? null : await transport.ReceiveAsync((int)left);
            if (line is null) throw new McpException($"no answer to {method} from the MCP server within {timeoutMs} ms");
            RpcMessage m;
            try
            {
                m = JsonRpc.Parse(line);
            }
            catch (ArgumentException e)
            {
                throw new McpException("the MCP server sent something that is not a message: " + e.Message);
            }
            if (!m.IsResponse || m.Id != id.ToString()) continue;
            if (m.Error is { } error)
            {
                string message = error.TryGetProperty("message", out JsonElement msg) ? msg.ToString() : "";
                string code = error.TryGetProperty("code", out JsonElement c) ? c.ToString() : "";
                throw new McpException($"{method} failed: {message} (code {code})");
            }
            return m.Result ?? throw new McpException($"{method} gave neither a result nor an error");
        }
    }
}
