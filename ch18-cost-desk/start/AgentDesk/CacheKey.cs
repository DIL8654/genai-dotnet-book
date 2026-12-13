namespace AgentDesk;

/// <summary>
/// THE LAB OF CHAPTER 18. The name under which an answer is kept. Two calls get the same key only if they would
/// get the same answer for the same customer. A wrong key is worse than no cache: too loose, and one customer is
/// given another's answer; too strict, and the cache never hits.
///
/// The key is the SHA-256 of one text, written as 64 lowercase hex digits. The text is built like this (every line ends with "\n"):
///   1. the line "v1" (so that a new format can never match an old key),
///   2. the tenant, exactly as given (case counts),
///   3. one line for each message, in order: the role in lower case (system, user, assistant), a colon, then the message
///      text with every run of white space (spaces, tabs, new lines) changed to ONE space and the ends trimmed.
///      Case counts: a ticket id or a name can change the answer.
/// Use UTF-8. A null tenant or null message list is an <see cref="ArgumentException"/>.
/// </summary>
public static class CacheKey
{
    public static string Of(string? tenant, IReadOnlyList<Turn>? messages)
    {
        // YOUR CODE HERE (final/ has the answer)
        return "";
    }
}
