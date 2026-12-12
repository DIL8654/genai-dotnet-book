namespace TriageDesk;

/// <summary>Counts the steps of a tool loop and stops it. A loop without a limit is a bill without a limit.</summary>
public sealed class LoopGuard(int maxSteps)
{
    public int Steps { get; private set; }

    /// <summary>Call once per step. Throws on the step after the last allowed one.</summary>
    public void Next()
    {
        Steps++;
        if (Steps > maxSteps)
        {
            throw new StepLimitException(maxSteps);
        }
    }
}

public sealed class StepLimitException(int max)
    : Exception($"Stopped after {max} tool steps. The model kept asking for more.");
