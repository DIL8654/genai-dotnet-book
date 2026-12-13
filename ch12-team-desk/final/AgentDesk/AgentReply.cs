using System.Globalization;
using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// Reads the model's reply as one JSON object:
///   {"tool": "lookup_ticket", "args": {"id": "T-1001"}}   or   {"final": "the answer"}
/// Small models often wrap the JSON in a code fence or add a sentence around it, so we take the text from the first
/// { to the last }. Anything else is Invalid, and the loop asks again.
/// </summary>
public static class AgentReply
{
    public static AgentAction Parse(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply)) return new AgentAction.Invalid("the reply was empty");
        int start = reply.IndexOf('{');
        int end = reply.LastIndexOf('}');
        if (start < 0 || end < start) return new AgentAction.Invalid("there is no JSON object in the reply");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(reply[start..(end + 1)]);
        }
        catch (JsonException e)
        {
            return new AgentAction.Invalid($"the JSON could not be read ({e.Message})");
        }

        using (doc)
        {
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new AgentAction.Invalid("the JSON is not an object");

            if (root.TryGetProperty("final", out JsonElement final) && final.ValueKind == JsonValueKind.String)
                return new AgentAction.Finish(final.GetString()!);

            if (root.TryGetProperty("tool", out JsonElement tool) && tool.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(tool.GetString()))
            {
                var args = new Dictionary<string, string>();
                if (root.TryGetProperty("args", out JsonElement raw) && raw.ValueKind == JsonValueKind.Object)
                    foreach (JsonProperty p in raw.EnumerateObject()) args[p.Name] = Text(p.Value);
                return new AgentAction.CallTool(tool.GetString()!.Trim(), args);
            }
            return new AgentAction.Invalid("the object has neither \"tool\" nor \"final\"");
        }
    }

    /// <summary>A whole number is shown as 5, not 5.0.</summary>
    private static string Text(JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.String) return v.GetString()!;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d))
            return d == Math.Round(d) ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString(CultureInfo.InvariantCulture);
        return v.GetRawText();
    }
}
