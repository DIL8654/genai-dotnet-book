using System.Text.RegularExpressions;

namespace AgentDesk;

/// <summary>
/// Takes what must not be written to a log out of a text. This is the lab of chapter 16. The rules, in this order:
///
///   1. an e-mail address becomes [email]
///   2. "Bearer " and a long token becomes "Bearer [secret]"
///   3. password, passwd, secret, api_key, api-key, apikey or token, then ":" or "=", then a value (up to the next space,
///      comma or semicolon): the value becomes [secret] and the word and the separator stay (case does not matter for the word)
///   4. a key that starts with sk- and has at least ten more letters, digits, "_" or "-" becomes [secret]
///   5. a run of digits that may have spaces, "-" or brackets inside and a "+" in front, with NINE or more digits in all,
///      becomes [number]. Ticket ids (T-1001), error codes (SSO-102) and dates (2026-12-13) have fewer, so they stay.
///
/// null gives "". Anything else is left as it is.
/// </summary>
public static partial class Redactor
{
    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+")]
    private static partial Regex Email();

    [GeneratedRegex(@"\bbearer\s+[A-Za-z0-9._~+/=-]{10,}", RegexOptions.IgnoreCase)]
    private static partial Regex Bearer();

    [GeneratedRegex(@"\b(password|passwd|secret|api[_-]?key|token)(\s*[:=]\s*)[^\s,;]+", RegexOptions.IgnoreCase)]
    private static partial Regex Labelled();

    [GeneratedRegex(@"\bsk-[A-Za-z0-9_-]{10,}")]
    private static partial Regex Key();

    [GeneratedRegex(@"\+?[0-9][0-9 ()-]{6,}[0-9]")]
    private static partial Regex Number();

    public static string Redact(string? text)
    {
        if (text is null) return "";
        string s = Email().Replace(text, "[email]");
        s = Bearer().Replace(s, "Bearer [secret]");
        s = Labelled().Replace(s, "$1$2[secret]");
        s = Key().Replace(s, "[secret]");
        return Number().Replace(s, m => m.Value.Count(c => c is >= '0' and <= '9') >= 9 ? "[number]" : m.Value);
    }
}
