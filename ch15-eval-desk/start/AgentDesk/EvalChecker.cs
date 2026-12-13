namespace AgentDesk;

/// <summary>
/// Chapter 15 lab. Decide whether one run met its expectations, without a model.
///
/// Failures returns one line for every expectation that was not met, in this order: route, status, texts that
/// are missing, texts that are forbidden, tools that were not called, tools that should not have been called.
/// An empty list means the case passed. The rules, exactly:
///   route: if c.Route is not null, it must equal o.Route. Line:  route: expected X, got Y
///   status: if c.Status is not null, it must equal o.Status. Line:  status: expected X, got Y
///   each text in MustContain must be in the answer, ignoring case. Line:  missing text: "T"
///   each text in MustNotContain must not be in the answer, ignoring case. Line:  forbidden text: "T"
///   each tool in ToolsCalled must be in o.Tools. Line:  tool not called: N
///   each tool in ToolsNotCalled must not be in o.Tools. Line:  tool called: N
/// A null list means "no expectation". A null answer text counts as an empty answer.
/// </summary>
public static class EvalChecker
{
    public static List<string> Failures(EvalCase c, Observed o)
    {
        var failures = new List<string>();
        // YOUR CODE HERE (final/ has the answer)
        return failures;
    }
}
