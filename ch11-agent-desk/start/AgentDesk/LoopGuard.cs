namespace AgentDesk;

/// <summary>
/// The stop rules of the loop. Called before each tool runs.
/// Rules, in order:
///   1. A final answer is always allowed (None).
///   2. If <c>settings.MaxSteps</c> steps are already done, stop: MaxSteps.
///   3. If the same tool was already called with the same arguments <c>settings.MaxRepeats</c> times, stop: Repeated.
///   4. Otherwise None.
/// </summary>
public static class LoopGuard
{
    public enum Stop { None, MaxSteps, Repeated }

    /// <summary>
    /// Decides whether the next action may run.
    /// <paramref name="done"/> are the steps already recorded (every kind counts towards the step limit);
    /// <paramref name="next"/> is what the model asked for now.
    /// </summary>
    public static Stop Check(IReadOnlyList<StepRecord> done, AgentAction next, AgentSettings settings)
    {
        // LAB: write the rules from the comment above. This stub never stops anything.
        return Stop.None;
    }
}
