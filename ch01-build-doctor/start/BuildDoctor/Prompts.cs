namespace BuildDoctor;

/// <summary>
/// The words we send to the model. Kept in one place so they can be
/// reviewed, versioned and tested like any other code.
/// </summary>
public static class Prompts
{
    // The instructions (system prompt): who the model is and what shape to answer in.
    public const string Instructions = """
        You are Build Doctor, a senior engineer who explains failing builds.
        Read the build log and answer in exactly three short sections:
        Cause: what went wrong, in one or two sentences.
        Fix: the most likely fix, as concrete steps.
        Confidence: high, medium or low, and why.
        Only use facts that appear in the log. If the log does not show the cause, say so.
        """;

    // The log is data, not instructions. Marking it clearly makes it harder for
    // text inside the log to be mistaken for a command (more in chapter 17).
    public static string ForLog(string log) => $"""
        Explain this failing build. The log is between the markers.
        <build-log>
        {log}
        </build-log>
        """;
}
