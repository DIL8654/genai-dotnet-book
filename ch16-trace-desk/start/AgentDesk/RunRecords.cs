namespace AgentDesk;

/// <summary>
/// One thing that happened in a run. <c>Kind</c> is one of:
/// tool (a tool ran), final (the model finished), invalid (the reply could not be read), unknown (no such tool),
/// denied (a person said no), pending (waiting for a person), stop (a limit ended the run).
/// </summary>
public sealed record StepRecord(int N, string Kind, string Raw, string Tool, IReadOnlyDictionary<string, string> Args, string Observation);

/// <summary>Everything needed to continue a run later: who asked, what, and every step so far.</summary>
public sealed record RunState(string RunId, string Tenant, string Question, IReadOnlyList<StepRecord> Steps);

public enum AgentStatus
{
    /// <summary>The model gave a final answer.</summary>
    Done,
    /// <summary>The step limit was reached.</summary>
    StoppedSteps,
    /// <summary>The model kept repeating the same call.</summary>
    StoppedRepeat,
    /// <summary>A tool needs a person's yes. The run is saved. Use <c>resume</c>.</summary>
    Waiting,
    /// <summary>The run used its budget (calls, characters or time). The run is saved.</summary>
    StoppedBudget,
    /// <summary>The chat model failed (network, server). The run is saved, so you can resume.</summary>
    Failed,
}

/// <summary>How a run ended, and everything that happened in it.</summary>
public sealed record AgentResult(AgentStatus Status, string Text, IReadOnlyList<StepRecord> Steps);
