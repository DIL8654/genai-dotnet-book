using System.Globalization;

namespace AgentDesk;

/// <summary>
/// One piece of work inside a run, with its start and end. Kind is "run" (the whole request), "model" (one call to the
/// chat model, a retry is its own span) or "tool" (one tool that ran). Parent is the id of the span it ran inside, or -1
/// for the root. Status is "ok" or "error". Attrs holds small facts as text: sizes, counts, names. It never holds what
/// was said to the model or what the model said.
/// </summary>
public sealed record Span(int Id, int Parent, string Kind, string Name, long StartMs, long EndMs, string Status,
    IReadOnlyDictionary<string, string> Attrs)
{
    public long Millis => EndMs - StartMs;

    public bool Ok => Status == "ok";

    /// <summary>A number kept in Attrs, or 0 when it is missing or is not a number.</summary>
    public long Num(string key) =>
        Attrs.TryGetValue(key, out string? v) && long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? n : 0;
}

/// <summary>
/// Everything we keep about one run: who asked, how it ended, and the spans in the order they started. The question is
/// stored already cleaned (see <see cref="Redactor"/>). Answers and prompts are not stored at all.
/// </summary>
public sealed record Trace(string Id, string Tenant, string Question, string Route, string Status, long StartMs, long EndMs,
    IReadOnlyList<Span> Spans)
{
    /// <summary>End statuses that mean the system failed. STOPPED (waiting for a person) and REFUSED are normal.</summary>
    private static readonly HashSet<string> BadStatuses = ["FAILED", "OVER_BUDGET", "BAD_PLAN", "ERROR"];

    public long Millis => EndMs - StartMs;

    public bool Bad => BadStatuses.Contains(Status);

    public List<Span> OfKind(string kind) => Spans.Where(s => s.Kind == kind).ToList();

    public int ModelCalls => OfKind("model").Count;

    public int FailedModelCalls => OfKind("model").Count(s => !s.Ok);

    public int ToolCalls => OfKind("tool").Count;

    public long TokensIn => OfKind("model").Sum(s => s.Num("tokens_in"));

    public long TokensOut => OfKind("model").Sum(s => s.Num("tokens_out"));

    /// <summary>The names of the tools that ran, in order. A tool that ran twice shows twice.</summary>
    public List<string> ToolNames => OfKind("tool").Select(s => s.Name).ToList();
}
