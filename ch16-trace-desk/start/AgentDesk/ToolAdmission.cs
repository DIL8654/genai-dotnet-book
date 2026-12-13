using System.Text.RegularExpressions;

namespace AgentDesk;

/// <summary>
/// Which of the tools a server offers become tools of the agent. THE LAB of this chapter.
///
/// A server's tool list is text from outside, and it ends up in the prompt. So we decide, not the server.
/// Return one <see cref="Decision"/> for each offered tool, in the same order, using these rules. For each tool check in this order:
///   1. The name does not match NAME ([a-z][a-z0-9_]{0,39}):    rejected, reason "invalid name"
///   2. The name is in localNames (a local tool has it):          rejected, reason "name clashes with a local tool"
///   3. The name is not in policy.Allow:                          rejected, reason "not on the allow list"
///   4. The name was already admitted earlier in the list:        rejected, reason "duplicate name"
/// Otherwise it is admitted, with reason "ok", and:
///   - NeedsApproval is true unless the name is in policy.ReadOnly
///   - the description has every run of white space (including new lines) replaced by one space, is trimmed, and if it
///     is longer than policy.MaxDescriptionChars it is cut to that length, ending in "..." (so the whole text has exactly that length)
///   - Params keeps only the argument names that match ARG ([A-Za-z_][A-Za-z0-9_]{0,39}), in order
/// A rejected tool has NeedsApproval true, an empty description and no params.
/// </summary>
public static class ToolAdmission
{
    public static readonly Regex Name = new(@"\A[a-z][a-z0-9_]{0,39}\z");
    public static readonly Regex Arg = new(@"\A[A-Za-z_][A-Za-z0-9_]{0,39}\z");

    public sealed record Decision(string Name, bool Admitted, bool NeedsApproval, string Description, IReadOnlyList<string> Params, string Reason);

    public static List<Decision> Admit(IReadOnlyList<RemoteToolInfo> offered, McpPolicy policy, IReadOnlySet<string> localNames)
    {
        var decisions = new List<Decision>();
        var admitted = new HashSet<string>();
        foreach (RemoteToolInfo t in offered)
        {
            string? reason = null;
            if (!Name.IsMatch(t.Name)) reason = "invalid name";
            else if (localNames.Contains(t.Name)) reason = "name clashes with a local tool";
            else if (!policy.Allow.Contains(t.Name)) reason = "not on the allow list";
            else if (admitted.Contains(t.Name)) reason = "duplicate name";

            if (reason is not null)
            {
                decisions.Add(new Decision(t.Name, false, true, "", new List<string>(), reason));
                continue;
            }
            admitted.Add(t.Name);
            string text = Regex.Replace(t.Description ?? "", @"\s+", " ").Trim();
            if (text.Length > policy.MaxDescriptionChars)
                text = text[..Math.Max(0, policy.MaxDescriptionChars - 3)] + "...";
            List<string> args = t.Params.Where(p => Arg.IsMatch(p)).ToList();
            decisions.Add(new Decision(t.Name, true, !policy.ReadOnly.Contains(t.Name), text, args, "ok"));
        }
        return decisions;
    }
}
