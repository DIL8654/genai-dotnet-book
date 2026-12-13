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
///
/// Tip: System.Text.RegularExpressions is enough. Do the rules in the order above.
/// </summary>
public static class Redactor
{
    public static string Redact(string? text)
    {
        // YOUR CODE HERE (final/ has the answer)
        return text ?? "";
    }
}
