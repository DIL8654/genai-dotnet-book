namespace AgentDesk;

public enum TeamStatus
{
    /// <summary>There is a final answer.</summary>
    Done,
    /// <summary>The router said the message is not about our product or tickets.</summary>
    Refused,
    /// <summary>The planner could not make an acceptable plan, even after one correction.</summary>
    BadPlan,
    /// <summary>A specialist did not finish (a limit, or an approval that is still open). The team stopped.</summary>
    Stopped,
    /// <summary>The run used its budget before it could finish.</summary>
    OverBudget,
    /// <summary>The chat model could not be reached.</summary>
    Failed,
}

/// <summary>One specialist's work: what it was asked, how the run ended, and its saved run id.</summary>
public sealed record TeamOutcome(string Specialist, string Task, string RunId, AgentResult Result);

/// <summary>How a team run ended.</summary>
/// <param name="Route">What the router chose: a specialist name, "plan" or "none".</param>
/// <param name="Plan">The plan, when the route was "plan", otherwise null.</param>
/// <param name="Outcomes">What each specialist did, in order.</param>
public sealed record TeamResult(TeamStatus Status, string Text, string Route, Plan? Plan, IReadOnlyList<TeamOutcome> Outcomes);
