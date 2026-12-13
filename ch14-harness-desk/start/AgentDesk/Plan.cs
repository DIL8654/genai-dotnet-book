using System.Text.Json;

namespace AgentDesk;

/// <summary>A plan is data: a list of steps, each given to one specialist. Code can read it, check it, show it and save it.</summary>
/// <param name="Steps">The steps, in order.</param>
public sealed record Plan(IReadOnlyList<PlanStep> Steps);

/// <summary>One step: the name of the specialist that does it, and what it must do, in one sentence.</summary>
public sealed record PlanStep(string Specialist, string Task);

/// <summary>
/// Reads the planner's reply: {"steps": [{"specialist": "kb", "task": "..."}, ...]}.
/// Like <see cref="AgentReply"/>, it takes the text from the first { to the last }, so a code fence does no harm.
/// It only reads the shape. Whether the plan is acceptable is decided by <see cref="PlanCheck"/>.
/// </summary>
public static class PlanParser
{
    /// <summary>Exactly one of the two fields is set.</summary>
    public sealed record Result(Plan? Plan, string? Problem);

    public static Result Parse(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply)) return new Result(null, "the reply was empty");
        int start = reply.IndexOf('{');
        int end = reply.LastIndexOf('}');
        if (start < 0 || end < start) return new Result(null, "there is no JSON object in the reply");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(reply[start..(end + 1)]);
        }
        catch (JsonException e)
        {
            return new Result(null, $"the JSON could not be read ({e.Message})");
        }

        using (doc)
        {
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("steps", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
                return new Result(null, "the object has no \"steps\" list");

            var steps = new List<PlanStep>();
            foreach (JsonElement e in list.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) return new Result(null, "a step is not an object");
                steps.Add(new PlanStep(Text(e, "specialist"), Text(e, "task")));
            }
            return new Result(new Plan(steps), null);
        }
    }

    private static string Text(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
}
