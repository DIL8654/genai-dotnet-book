namespace PromptPacker;

/// <summary>Chooses which recent turns of a conversation still fit.</summary>
public static class HistoryWindow
{
    /// <summary>
    /// Keep the newest turns that fit in <paramref name="budget"/> tokens.
    /// Rules: walk from the newest turn backwards, stop at the first turn that does not fit (the kept turns
    /// stay one unbroken run), return them in their original order, and never start with an assistant turn,
    /// because an answer without its question confuses the model.
    /// </summary>
    public static List<Turn> Trim(IReadOnlyList<Turn> turns, int budget)
    {
        var kept = new List<Turn>();
        int used = 0;
        for (int i = turns.Count - 1; i >= 0; i--)
        {
            int cost = Tokens.Of(turns[i]);
            if (used + cost > budget) break;
            used += cost;
            kept.Add(turns[i]);
        }
        kept.Reverse();
        if (kept.Count > 0 && kept[0].Role == Role.Assistant) kept.RemoveAt(0);
        return kept;
    }
}
