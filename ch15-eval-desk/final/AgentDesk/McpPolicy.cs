namespace AgentDesk;

/// <summary>
/// What THIS program decides about tools that come from a server it does not control.
/// </summary>
/// <param name="Allow">The only tool names we accept. Everything else the server offers is ignored.</param>
/// <param name="ReadOnly">The accepted tools that we have checked and know only read. Every other accepted tool needs approval.
/// The server's own "read only" hint is not used: a server can say anything.</param>
/// <param name="MaxDescriptionChars">Descriptions go into the prompt, so they are cut to this length.</param>
public sealed record McpPolicy(IReadOnlySet<string> Allow, IReadOnlySet<string> ReadOnly, int MaxDescriptionChars)
{
    /// <summary>From two comma separated lists, as in the settings.</summary>
    public static McpPolicy Of(string allowCsv, string readOnlyCsv, int maxDescriptionChars) =>
        new(Csv(allowCsv), Csv(readOnlyCsv), maxDescriptionChars);

    private static HashSet<string> Csv(string text) =>
        text.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToHashSet();
}
