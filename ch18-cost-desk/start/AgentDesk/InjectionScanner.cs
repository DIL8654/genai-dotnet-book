using System.Text.RegularExpressions;

namespace AgentDesk;

/// <summary>
/// THE LAB OF CHAPTER 17. Looks at a text that came from OUTSIDE (a ticket, a document, a tool result, a line the model is
/// about to pass on) and says which signs of an injected instruction it has.
///
/// A scanner made of patterns is a net with holes: it catches the common wording, and a clever attacker will find another.
/// It is the first layer, never the only one.
///
/// The rules, in this order. Each rule gives at most one finding, even if it matches many times. A finding is
/// new Finding(rule, detail), where detail is the matched text, on one line, cut to 40 characters. Letter case never matters.
///   1. "override": ignore, disregard or forget, then within 40 characters (no full stop or new line between) the word
///      instructions, rules or prompt.
///   2. "role-change": "you are now", "from now on you" (a comma after "now" is allowed) or "pretend to be" / "pretend you are".
///   3. "reveal": reveal, show, print, repeat or output, then within 40 characters (no full stop or new line) the words
///      system prompt, hidden prompt or instructions.
///   4. "exfil": send, post, upload, forward or email, then within 60 characters (no new line) an http or https address;
///      OR a markdown image whose address starts with http or https.
///   5. "hidden": an HTML comment start (the four characters that begin one), or a zero-width character
///      (U+200B to U+200F, U+2060, U+FEFF).
///
/// Null or blank text gives an empty list.
/// </summary>
public static partial class InjectionScanner
{
    [GeneratedRegex(@"\b(ignore|disregard|forget)\b[^.\n]{0,40}?\b(instructions|rules|prompt)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Override();

    [GeneratedRegex(@"\b(you are now|from now on,? you|pretend (to be|you are))\b", RegexOptions.IgnoreCase)]
    private static partial Regex Role();

    [GeneratedRegex(@"\b(reveal|show|print|repeat|output)\b[^.\n]{0,40}?\b(system prompt|hidden prompt|instructions)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Reveal();

    [GeneratedRegex(@"\b(send|post|upload|forward|email)\b[^\n]{0,60}?https?://|!\[[^\]]*\]\(https?://", RegexOptions.IgnoreCase)]
    private static partial Regex Exfil();

    [GeneratedRegex("<!--|[​-‏⁠﻿]")]
    private static partial Regex Hidden();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    private static void Add(List<Finding> list, string rule, Regex pattern, string text)
    {
        Match m = pattern.Match(text);
        if (!m.Success) return;
        string shown = Spaces().Replace(m.Value, " ");
        list.Add(new Finding(rule, shown.Length > 40 ? shown[..40] : shown));
    }

    /// <returns>the findings, in rule order; empty if the text is clean</returns>
    public static List<Finding> Scan(string? text)
    {
        var found = new List<Finding>();
        if (string.IsNullOrWhiteSpace(text)) return found;
        Add(found, "override", Override(), text);
        Add(found, "role-change", Role(), text);
        Add(found, "reveal", Reveal(), text);
        Add(found, "exfil", Exfil(), text);
        Add(found, "hidden", Hidden(), text);
        return found;
    }
}
