using System.Text;
using System.Text.Json;

namespace AgentDesk;

/// <summary>Something went wrong with an MCP server: no answer in time, the process ended, a protocol error, a bad reply.</summary>
public class McpException(string message) : Exception(message);

/// <summary>
/// A message that was read: a request (id and method), a notification (method only) or a response (id and result or error).
/// The id is kept as the text that must be echoed back: a number as it was, a string with its quotes.
/// </summary>
public sealed record RpcMessage(string? Id, string? Method, JsonElement? Params, JsonElement? Result, JsonElement? Error)
{
    public bool IsRequest => Id is not null && Method is not null;
    public bool IsNotification => Id is null && Method is not null;
    public bool IsResponse => Method is null && Id is not null;
}

/// <summary>
/// MCP speaks JSON-RPC 2.0: one JSON object per message. Over stdio each message is ONE LINE, so a message must never
/// contain a raw new line. <see cref="Quote"/> escapes them. The builders return finished lines.
/// </summary>
public static class JsonRpc
{
    public static string Quote(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append($"\\u{(int)c:x4}");
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    /// <summary>A JSON object whose values are all text, for example the arguments of a tool call.</summary>
    public static string StringObject(IEnumerable<KeyValuePair<string, string>> values) =>
        "{" + string.Join(",", values.Select(kv => Quote(kv.Key) + ":" + Quote(kv.Value))) + "}";

    public static string Request(long id, string method, string paramsJson) =>
        $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"method\":{Quote(method)},\"params\":{paramsJson}}}";

    public static string Notification(string method) =>
        $"{{\"jsonrpc\":\"2.0\",\"method\":{Quote(method)}}}";

    /// <param name="idJson">The id exactly as the request had it (a number or a quoted string), or "null".</param>
    public static string Result(string idJson, string resultJson) =>
        $"{{\"jsonrpc\":\"2.0\",\"id\":{idJson},\"result\":{resultJson}}}";

    public static string Error(string idJson, int code, string message) =>
        $"{{\"jsonrpc\":\"2.0\",\"id\":{idJson},\"error\":{{\"code\":{code},\"message\":{Quote(message)}}}}}";

    /// <summary>Reads one line. Throws <see cref="ArgumentException"/> if it is not a JSON-RPC 2.0 object.</summary>
    public static RpcMessage Parse(string line)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(line);
        }
        catch (JsonException e)
        {
            throw new ArgumentException("not JSON: " + e.Message);
        }
        using (doc)
        {
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("jsonrpc", out JsonElement version)
                || version.ValueKind != JsonValueKind.String || version.GetString() != "2.0")
                throw new ArgumentException("not a JSON-RPC 2.0 message");

            string? method = root.TryGetProperty("method", out JsonElement m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            return new RpcMessage(IdText(root), method, Object(root, "params"), Object(root, "result"), Object(root, "error"));
        }
    }

    private static JsonElement? Object(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Object ? e.Clone() : null;

    private static string? IdText(JsonElement root)
    {
        if (!root.TryGetProperty("id", out JsonElement id)) return null;
        return id.ValueKind switch
        {
            JsonValueKind.Number => id.GetRawText(),
            JsonValueKind.String => Quote(id.GetString()!),
            _ => null,
        };
    }
}
