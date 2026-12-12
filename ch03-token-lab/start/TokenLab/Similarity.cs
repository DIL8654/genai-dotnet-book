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
        // TODO (lab, section 3.11):
        // 1. Throw an ArgumentException if the two vectors have different lengths.
        // 2. Loop once, adding up: the dot product, and the squared length of each vector.
        // 3. If either squared length is 0, return 0.
        // 4. Return dot / (sqrt(lengthA) * sqrt(lengthB)).
        throw new NotImplementedException("Write Cosine, then run: dotnet test -p:Lab=start");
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
