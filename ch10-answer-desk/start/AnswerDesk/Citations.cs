using System.Text.RegularExpressions;

namespace AnswerDesk;

/// <summary>Reads the source labels that the model wrote into its answer, such as [S1] or [S1, S3].</summary>
public static partial class Citations
{
    [GeneratedRegex(@"\[\s*(S\d+(?:\s*[,;]\s*S\d+)*)\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex Group();

    [GeneratedRegex(@"S\d+", RegexOptions.IgnoreCase)]
    private static partial Regex Label();

    /// <summary>The labels in the answer, in upper case, each once, in the order they first appear.</summary>
    public static List<string> Labels(string answer)
    {
        var found = new List<string>();
        foreach (Match group in Group().Matches(answer))
        {
            foreach (Match label in Label().Matches(group.Groups[1].Value))
            {
                string name = label.Value.ToUpperInvariant();
                if (!found.Contains(name)) found.Add(name);
            }
        }
        return found;
    }
}
