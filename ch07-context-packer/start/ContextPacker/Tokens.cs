namespace PromptPacker;

/// <summary>The rough token rule from chapters 3 and 6: about four characters per token, rounded up.</summary>
public static class Tokens
{
    /// <summary>Extra tokens every message costs for its role and framing. A rough, round number.</summary>
    public const int PerMessage = 4;

    public static int Estimate(string text) => (text.Length + 3) / 4;

    public static int Of(Turn turn) => Estimate(turn.Text) + PerMessage;

    public static int Of(IEnumerable<Turn> turns) => turns.Sum(t => Of(t));
}
