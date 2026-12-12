namespace TokenLab;

/// <summary>One candidate and how close its meaning is to the query (1 is closest).</summary>
public sealed record Match(string Text, double Score);

/// <summary>Compares meaning, as numbers. No model needed: the vectors come in ready-made.</summary>
public static class Similarity
{
    /// <summary>
    /// Cosine similarity: the angle between two vectors, as a number from -1 to 1.
    /// 1 means the same direction (same meaning), 0 means unrelated, -1 means opposite.
    /// </summary>
    public static double Cosine(IReadOnlyList<float> a, IReadOnlyList<float> b)
    {
        if (a.Count != b.Count)
            throw new ArgumentException("Vectors must have the same length. Were they made by the same model?");

        double dot = 0, lengthA = 0, lengthB = 0;
        for (int i = 0; i < a.Count; i++)
        {
            dot += (double)a[i] * b[i];
            lengthA += (double)a[i] * a[i];
            lengthB += (double)b[i] * b[i];
        }
        // A vector of all zeros points nowhere, so say "unrelated" instead of dividing by zero.
        if (lengthA == 0 || lengthB == 0) return 0;
        return dot / (Math.Sqrt(lengthA) * Math.Sqrt(lengthB));
    }

    /// <summary>The <paramref name="top"/> candidates closest to the query, best first.</summary>
    public static IReadOnlyList<Match> Rank(
        IReadOnlyList<float> query, IReadOnlyList<(string Text, float[] Vector)> candidates, int top) =>
        candidates
            .Select(c => new Match(c.Text, Cosine(query, c.Vector)))
            .OrderByDescending(m => m.Score)
            .Take(top)
            .ToList();
}
