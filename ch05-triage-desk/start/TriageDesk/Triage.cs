namespace TriageDesk;

/// <summary>What we want from the model: a small, typed record instead of free text.</summary>
public sealed record Triage(string Category, string Priority, string Summary, bool NeedsHuman, string? CustomerId)
{
    /// <summary>The only values the model may use. Code decides this list, not the model.</summary>
    public static readonly string[] Categories = ["billing", "bug", "access", "question", "other"];
    public static readonly string[] Priorities = ["low", "normal", "high", "urgent"];
    public const int MaxSummary = 200;
}

/// <summary>Either a valid Triage, or a list of problems in plain words. Never both.</summary>
public sealed record ParseResult(Triage? Triage, IReadOnlyList<string> Errors)
{
    public bool Ok => Errors.Count == 0;

    public static ParseResult Failed(string error) => new(null, [error]);
}

/// <summary>A valid Triage, and how many model calls it took (1 or 2).</summary>
public sealed record TriageOutcome(Triage Triage, int Attempts);

/// <summary>The model could not give a valid answer, even after one repair attempt.</summary>
public sealed class TriageFailedException(IReadOnlyList<string> errors)
    : Exception("The model's answer was still invalid after a repair attempt: " + string.Join(" ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
