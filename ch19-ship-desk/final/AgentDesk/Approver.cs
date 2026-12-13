namespace AgentDesk;

public enum ApprovalDecision
{
    /// <summary>Run it now.</summary>
    Approve,
    /// <summary>Do not run it. The model is told.</summary>
    Deny,
    /// <summary>Nobody has answered yet. Save the run and stop. A person answers later with <c>resume</c>.</summary>
    Wait,
}

/// <summary>Asks a person whether a tool that changes something may run.</summary>
public interface IApprover
{
    ApprovalDecision Approve(string tool, IReadOnlyDictionary<string, string> args);
}

/// <summary>An approver made from a function.</summary>
public sealed class FuncApprover(Func<string, IReadOnlyDictionary<string, string>, ApprovalDecision> decide) : IApprover
{
    public ApprovalDecision Approve(string tool, IReadOnlyDictionary<string, string> args) => decide(tool, args);

    public static readonly IApprover Always = new FuncApprover((_, _) => ApprovalDecision.Approve);
    public static readonly IApprover Never = new FuncApprover((_, _) => ApprovalDecision.Deny);
    public static readonly IApprover Later = new FuncApprover((_, _) => ApprovalDecision.Wait);
}
