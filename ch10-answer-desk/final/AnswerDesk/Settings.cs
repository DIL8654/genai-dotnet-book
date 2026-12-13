namespace AnswerDesk;

/// <summary>The knobs of the answer flow, all in one place.</summary>
/// <param name="Candidates">How many pieces the search returns before the gate looks at them.</param>
/// <param name="MinScore">A piece closer than this is never used (cosine similarity, 0 to 1).</param>
/// <param name="Window">A piece this far below the best piece is not used either.</param>
/// <param name="MaxPieces">The most pieces that may go into one prompt.</param>
/// <param name="BudgetTokens">The most tokens one prompt may use (chapter 7's packer enforces it).</param>
/// <param name="HistoryTurns">How many saved turns are read from the conversation.</param>
public sealed record Settings(int Candidates, double MinScore, double Window, int MaxPieces, int BudgetTokens, int HistoryTurns)
{
    public static Settings Defaults { get; } = new(8, 0.55, 0.12, 4, 3000, 6);
}
