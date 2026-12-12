using System.Globalization;
using System.Text;

namespace MeaningSearch;

/// <summary>The small amount of maths vector search needs.</summary>
public static class Vectors
{
    /// <summary>Cosine similarity: 1 means the same direction, 0 unrelated, -1 opposite. Zero vectors score 0.</summary>
    public static double Cosine(float[] a, float[] b)
    {
        if (a.Length != b.Length) throw new ArgumentException($"Vectors have different sizes: {a.Length} and {b.Length}");
        double dot = 0, na = 0, nb = 0;
        for (int i = 0; i < a.Length; i++)
        {
            dot += (double)a[i] * b[i];
            na += (double)a[i] * a[i];
            nb += (double)b[i] * b[i];
        }
        return na == 0 || nb == 0 ? 0 : dot / (Math.Sqrt(na) * Math.Sqrt(nb));
    }

    /// <summary>The text form that pgvector reads: [0.1,0.2,0.3]. Always uses a dot, whatever the computer's language.</summary>
    public static string ToLiteral(float[] v)
    {
        var sb = new StringBuilder("[");
        for (int i = 0; i < v.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(v[i].ToString("R", CultureInfo.InvariantCulture));
        }
        return sb.Append(']').ToString();
    }
}
