namespace AgentDesk;

/// <summary>
/// A tool that lives in another process, shown to the agent as an ordinary <see cref="ITool"/>. The agent loop does not
/// know the difference. Name, description, argument names and the need for approval all come from OUR decision
/// (<see cref="ToolAdmission"/>), not from the server. Only arguments that the decision lists are sent on.
/// </summary>
public sealed class RemoteTool(McpClient client, ToolAdmission.Decision decision) : ITool
{
    public string Name => decision.Name;
    public string Description => decision.Description;
    public IReadOnlyList<string> Params => decision.Params;
    public bool NeedsApproval => decision.NeedsApproval;

    /// <summary>The context is not sent: the server was started for one tenant, and the identity belongs to the connection.</summary>
    public async Task<string> RunAsync(IReadOnlyDictionary<string, string> args, ToolContext context)
    {
        var sent = new Dictionary<string, string>();
        foreach (string p in decision.Params)
        {
            if (args.TryGetValue(p, out string? value)) sent[p] = value;
        }
        McpClient.CallResult r = await client.CallToolAsync(decision.Name, sent);
        return r.IsError ? "Tool error: " + r.Text : r.Text;
    }
}

/// <summary>Connects to a server and turns the tools we admit into tools of the agent.</summary>
public static class McpTools
{
    /// <param name="Tools">The admitted tools.</param>
    /// <param name="Decisions">What we decided for every tool the server offered, admitted or not.</param>
    public sealed record Connected(IReadOnlyList<ITool> Tools, IReadOnlyList<ToolAdmission.Decision> Decisions);

    public static async Task<Connected> ConnectAsync(McpClient client, McpPolicy policy, IReadOnlySet<string> localNames)
    {
        await client.InitializeAsync();
        List<ToolAdmission.Decision> decisions = ToolAdmission.Admit(await client.ListToolsAsync(), policy, localNames);
        var tools = new List<ITool>();
        foreach (ToolAdmission.Decision d in decisions)
        {
            if (d.Admitted) tools.Add(new RemoteTool(client, d));
        }
        return new Connected(tools, decisions);
    }
}
