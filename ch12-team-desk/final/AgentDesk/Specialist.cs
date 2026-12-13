namespace AgentDesk;

/// <summary>
/// One member of the team: a name, a line that tells the router and the planner what it is for, and its own small set
/// of tools. A specialist is not a new kind of thing. It is the agent loop of chapter 11 with fewer tools and a narrower job.
/// </summary>
public sealed record Specialist(string Name, string Description, ToolBox Tools);

/// <summary>Limits of the team, on top of the limits of each agent run.</summary>
public sealed record TeamSettings(int MaxPlanSteps = 4)
{
    public static TeamSettings Defaults => new();
}

/// <summary>The four instruction texts of the team, read from the samples folder.</summary>
public sealed record Prompts(string Router, string Planner, string Writer, string Specialist);
