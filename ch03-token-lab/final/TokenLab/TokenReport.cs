using System.Globalization;

namespace TokenLab;

/// <summary>Turns token numbers into lines a person can read. No model needed.</summary>
public static class TokenReport
{
    /// <summary>Pieces joined with "|", so you can see where each token starts. Newlines show as \n.</summary>
    public static string Pieces(IEnumerable<string> pieces) =>
        string.Join("|", pieces.Select(p => p.Replace("\r", "").Replace("\n", "\\n").Replace("\t", "\\t")));

    /// <summary>For example: "14 tokens, 52 characters, 3.7 characters per token".</summary>
    public static string Summary(string text, int tokens)
    {
        if (tokens == 0) return "0 tokens, 0 characters";
        double perToken = (double)text.Length / tokens;
        return string.Create(CultureInfo.InvariantCulture,
            $"{tokens} tokens, {text.Length} characters, {perToken:0.0} characters per token");
    }

    /// <summary>Our estimate next to the number the model reported.</summary>
    public static string Compare(int estimate, long? reported)
    {
        if (reported is null or <= 0) return $"estimate {estimate}, the model reported no usage";
        long diff = Math.Abs(estimate - reported.Value);
        long percent = (long)Math.Round(100.0 * diff / reported.Value);
        return $"estimate {estimate}, model reported {reported}: off by {diff} ({percent}%)";
    }
}
