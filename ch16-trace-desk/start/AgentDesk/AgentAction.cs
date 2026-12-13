namespace AgentDesk;

/// <summary>What the model asked for in one reply. Exactly one of the three.</summary>
public abstract record AgentAction
{
    /// <summary>"Run this tool with these arguments."</summary>
    public sealed record CallTool(string Tool, IReadOnlyDictionary<string, string> Args) : AgentAction;

    /// <summary>"I am done. This is my answer."</summary>
    public sealed record Finish(string Text) : AgentAction;

    /// <summary>The reply could not be read as an action. The loop tells the model and tries again.</summary>
    public sealed record Invalid(string Why) : AgentAction;
}

/// <summary>Records hold dictionaries by reference, so "same arguments" needs its own check.</summary>
public static class ArgMaps
{
    public static bool Same(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out string? v) && v == kv.Value);
}
