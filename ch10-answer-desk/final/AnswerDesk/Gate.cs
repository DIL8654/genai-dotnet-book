using System.Globalization;

namespace AnswerDesk;

/// <summary>What the gate decided about one search result: kept for the prompt, or dropped, and why.</summary>
public sealed record Decision(Hit Hit, bool Kept, string Reason);

/// <summary>
/// The gate decides which search results may go into the prompt. This is where the program learns to say
/// "I do not know": if nothing passes, the model is not asked at all.
///
/// Three rules, checked in this order for each result:
/// 1. The score must be at least <c>minScore</c>. A weak match is worse than none.
/// 2. The score must not be more than <c>window</c> below the best score. A piece far behind the best one
///    is probably about something else.
/// 3. At most <c>maxPieces</c> pieces are kept. The best ones win, because the list is best first.
/// </summary>
public static class Gate
{
    /// <summary>Scores are floating-point numbers, so "exactly 0.12 below" can come out a hair over. This forgives that.</summary>
    private const double Epsilon = 1e-9;

    /// <summary>
    /// One decision per hit, in the same order as the hits (best first).
    /// A kept hit has an empty reason. A dropped hit has a reason that says which rule dropped it.
    /// </summary>
    public static List<Decision> Decide(IReadOnlyList<Hit> hits, double minScore, double window, int maxPieces)
    {
        double best = hits.Count == 0 ? 0 : hits.Max(h => h.Score);
        var decisions = new List<Decision>();
        int kept = 0;
        foreach (Hit h in hits)
        {
            string reason = "";
            if (h.Score < minScore)
                reason = string.Create(CultureInfo.InvariantCulture, $"score {h.Score:0.000} is below the minimum {minScore:0.00}");
            else if (h.Score < best - window - Epsilon)
                reason = string.Create(CultureInfo.InvariantCulture, $"score {h.Score:0.000} is more than {window:0.00} below the best piece");
            else if (kept >= maxPieces)
                reason = $"the limit of {maxPieces} pieces is reached";
            if (reason.Length == 0) kept++;
            decisions.Add(new Decision(h, reason.Length == 0, reason));
        }
        return decisions;
    }
}
