namespace CostMeter;

/// <summary>The money arithmetic. Plain code, no model, no network.</summary>
public static class CostCalculator
{
    private const decimal Million = 1_000_000m;

    /// <summary>A rough token count: about one token per four characters. Rounds up. The model's own count wins after the call.</summary>
    public static long EstimateTokens(string text) => (text.Length + 3) / 4;

    /// <summary>What a call really cost, from the token counts. Price is per million tokens.</summary>
    public static decimal Cost(Usage usage, Price price)
    {
        // LAB: write this (book section 6.9).
        //   cost = (InputTokens * InputPerMillion + OutputTokens * OutputPerMillion) / Million
        // Use decimal, never double, for money. Million is defined above.
        return 0m;
    }

    /// <summary>The most a call could cost: the estimated prompt, plus the model using its whole output allowance.</summary>
    public static decimal WorstCase(string promptText, int maxOutputTokens, Price price)
    {
        // LAB: write this (book section 6.9).
        //   input tokens = EstimateTokens(promptText), output tokens = maxOutputTokens
        //   then reuse Cost(...)
        return 0m;
    }
}
