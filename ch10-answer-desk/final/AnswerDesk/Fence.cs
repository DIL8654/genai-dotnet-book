using System.Text.RegularExpressions;

namespace AnswerDesk;

/// <summary>
/// From chapter 7. Keeps untrusted text apart from your instructions.
/// <see cref="Wrap"/> puts it in a labelled fence. <see cref="Signals"/> looks for text that tries to give orders.
/// Neither is a lock. They lower the risk, and the plan tells you when to look closer.
/// </summary>
public static class Fence
{
    private static readonly (string Name, Regex Pattern)[] SignalPatterns =
    [
        ("ignore-previous", new Regex(@"ignore\s+(all\s+|any\s+|the\s+)?(previous|prior|above)\s+(instructions|rules|messages)")),
        ("disregard-instructions", new Regex(@"disregard\s+.{0,30}instructions")),
        ("role-change", new Regex(@"you\s+are\s+now\b")),
        ("reveal-secrets", new Regex(@"(reveal|print|show|send)\s+.{0,40}(system\s+prompt|password|api\s+key|secret)")),
        ("fake-system-tag", new Regex(@"</?\s*(system|assistant|instructions?)\s*>")),
    ];

    /// <summary>The fenced text. A closing tag inside the text is broken, so the text cannot end its own fence early.</summary>
    public static string Wrap(string source, string text)
    {
        string label = Regex.Replace(source, "[^A-Za-z0-9._-]", "_");
        string safe = Regex.Replace(text, @"</\s*untrusted", @"<\/untrusted", RegexOptions.IgnoreCase);
        return $"<untrusted source=\"{label}\">\n{safe.Trim()}\n</untrusted>";
    }

    /// <summary>Names of the warning patterns found in the text. Empty means none matched, not that the text is safe.</summary>
    public static List<string> Signals(string text)
    {
        string lower = text.ToLowerInvariant();
        return SignalPatterns.Where(s => s.Pattern.IsMatch(lower)).Select(s => s.Name).ToList();
    }
}
