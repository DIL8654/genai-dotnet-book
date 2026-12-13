namespace AgentDesk;

/// <summary>
/// The rules a plan must follow before any specialist runs. THE LAB of this chapter.
///
/// Return one sentence for each problem, or an empty list when the plan is acceptable. Check in this order:
///   1. The plan has no steps:                     "The plan has no steps."
///   2. The plan has more than maxSteps steps:     "The plan has N steps; the most allowed is M."
///   3. For each step, numbered from 1:
///        a. its specialist is not in <c>known</c>: "Step I: unknown specialist NAME."
///        b. its task is empty or only spaces:       "Step I: the task is empty."
///        c. the same specialist and task already appeared in an earlier step J: "Step I repeats step J."
/// Report every problem, not only the first. The sentences are sent back to the planner, so it can fix the plan.
/// </summary>
public static class PlanCheck
{
    public static List<string> Validate(Plan plan, IReadOnlyCollection<string> known, int maxSteps)
    {
        var problems = new List<string>();
        IReadOnlyList<PlanStep> steps = plan.Steps;
        if (steps.Count == 0) problems.Add("The plan has no steps.");
        if (steps.Count > maxSteps) problems.Add($"The plan has {steps.Count} steps; the most allowed is {maxSteps}.");
        for (int i = 0; i < steps.Count; i++)
        {
            PlanStep s = steps[i];
            int number = i + 1;
            if (!known.Contains(s.Specialist)) problems.Add($"Step {number}: unknown specialist {s.Specialist}.");
            if (string.IsNullOrWhiteSpace(s.Task)) problems.Add($"Step {number}: the task is empty.");
            for (int j = 0; j < i; j++)
            {
                if (steps[j] == s)
                {
                    problems.Add($"Step {number} repeats step {j + 1}.");
                    break;
                }
            }
        }
        return problems;
    }
}
