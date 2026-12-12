using System.Text.RegularExpressions;

namespace BuildDoctor;

/// <summary>
/// Hides secrets before the log is sent anywhere. Build logs often print
/// tokens and passwords; a model call is a copy of your data, so mask first.
/// The patterns are a safety net, not a guarantee: keep secrets out of logs.
/// </summary>
public static partial class SecretMasker
{
    public const string Mask = "***";

    public static string Hide(string text)
    {
        // key=value or key: value, for names that usually hold secrets.
        text = KeyValueSecret().Replace(text, m => $"{m.Groups["key"].Value}{m.Groups["sep"].Value}{Mask}");
        // Authorization headers.
        text = BearerToken().Replace(text, $"Bearer {Mask}");
        // Well-known token shapes: GitHub tokens and AWS access key ids.
        text = GitHubToken().Replace(text, Mask);
        text = AwsAccessKey().Replace(text, Mask);
        return text;
    }

    [GeneratedRegex(@"(?<key>\b(?:password|passwd|pwd|secret|token|api[_-]?key)\b)(?<sep>\s*[:=]\s*)\S+",
        RegexOptions.IgnoreCase)]
    private static partial Regex KeyValueSecret();

    [GeneratedRegex(@"Bearer\s+[A-Za-z0-9._~+/=-]+")]
    private static partial Regex BearerToken();

    [GeneratedRegex(@"\bgh[pousr]_[A-Za-z0-9]{20,}\b")]
    private static partial Regex GitHubToken();

    [GeneratedRegex(@"\bAKIA[0-9A-Z]{16}\b")]
    private static partial Regex AwsAccessKey();
}
