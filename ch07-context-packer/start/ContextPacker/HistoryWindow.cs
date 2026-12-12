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
        // LAB: write this (book section 7.9).
        //   1. Walk from the newest turn to the oldest. Add Tokens.Of(turn) to a running total.
        //   2. Stop at the first turn that would push the total over the budget.
        //   3. Put the kept turns back in their original order.
        //   4. If the first kept turn is an assistant turn, remove it.
        return [];
    }
}
