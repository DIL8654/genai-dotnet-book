namespace AgentDesk;

/// <summary>
/// The limits of one agent run. An agent is a loop, and a loop needs a way to stop.
/// </summary>
/// <param name="MaxSteps">The most steps (model calls that did something) before the run is stopped.</param>
/// <param name="MaxRepeats">The most times the same tool may be called with the same arguments.</param>
/// <param name="MaxObservationChars">A tool result longer than this is cut, so one result cannot fill the prompt.</param>
public sealed record AgentSettings(int MaxSteps = 6, int MaxRepeats = 2, int MaxObservationChars = 1500)
{
    public static AgentSettings Defaults => new();
}
