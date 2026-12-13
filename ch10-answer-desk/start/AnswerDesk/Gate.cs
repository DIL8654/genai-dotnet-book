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
    /// <summary>
    /// One decision per hit, in the same order as the hits (best first).
    /// A kept hit has an empty reason. A dropped hit has a reason that says which rule dropped it.
    /// </summary>
    public static List<Decision> Decide(IReadOnlyList<Hit> hits, double minScore, double window, int maxPieces)
    {
        // LAB: write this (book section 10.10).
        // For now it keeps everything, so the program runs, but it never says "not found". The tests tell you what is missing.
        return hits.Select(h => new Decision(h, true, "")).ToList();
    }
}
