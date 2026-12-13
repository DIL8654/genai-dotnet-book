using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// The router reads one customer message and picks one route: the name of a specialist, "plan" (the message needs
/// several specialists in order) or "none" (not our business). It is one model call with a tiny, fixed answer.
/// If the reply cannot be read, or names a route that does not exist, the route is "plan": the general path.
/// </summary>
/// <param name="template">The instructions; the text {{routes}} is replaced by one line per specialist.</param>
public sealed class Router(IChat chat, string template, IReadOnlyDictionary<string, Specialist> team)
{
    public const string PlanRoute = "plan";
    public const string NoneRoute = "none";

    /// <summary>Asks the model. A failing model throws, and the caller decides what to do.</summary>
    public async Task<string> RouteAsync(string question)
    {
        string routes = string.Join("\n", team.Values.Select(s => $"- {s.Name}: {s.Description}"));
        string system = template.Replace("{{routes}}", routes);
        string reply = await chat.CompleteAsync([new Turn(Role.System, system), new Turn(Role.User, question)]);
        return Parse(reply, team.Keys) ?? PlanRoute;
    }

    /// <summary>Reads {"route": "NAME"} and returns NAME if it is a specialist, "plan" or "none". Otherwise null.</summary>
    internal static string? Parse(string? reply, IEnumerable<string> specialists)
    {
        if (reply is null) return null;
        int start = reply.IndexOf('{');
        int end = reply.LastIndexOf('}');
        if (start < 0 || end < start) return null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(reply[start..(end + 1)]);
            JsonElement root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("route", out JsonElement r) && r.ValueKind == JsonValueKind.String)
            {
                string name = r.GetString()!.Trim().ToLowerInvariant();
                if (specialists.Contains(name) || name == PlanRoute || name == NoneRoute) return name;
            }
        }
        catch (JsonException)
        {
        }
        return null;
    }
}
