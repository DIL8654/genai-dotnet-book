namespace AgentDesk;

/// <summary>
/// What a tool may know that the model did NOT choose. The tenant comes from the signed-in customer, never from the
/// model's arguments, so a model that is tricked cannot ask for another tenant's data.
/// </summary>
public sealed record ToolContext(string Tenant, string RunId);

/// <summary>One thing the agent may do. A tool is plain code: a name, a description the model reads, and a method.</summary>
public interface ITool
{
    string Name { get; }

    /// <summary>One or two sentences that tell the model when to use it.</summary>
    string Description { get; }

    /// <summary>The names of the arguments the model must give.</summary>
    IReadOnlyList<string> Params { get; }

    /// <summary>True when a person must say yes before the tool runs (it changes something).</summary>
    bool NeedsApproval { get; }

    /// <summary>Runs the tool. The result is text. Throw <see cref="ArgumentException"/> for bad arguments.</summary>
    Task<string> RunAsync(IReadOnlyDictionary<string, string> args, ToolContext context);
}

/// <summary>A tool made from a function, so each tool is a few lines.</summary>
public sealed class FuncTool(string name, string description, IReadOnlyList<string> parameters, bool needsApproval,
    Func<IReadOnlyDictionary<string, string>, ToolContext, Task<string>> run) : ITool
{
    public string Name => name;
    public string Description => description;
    public IReadOnlyList<string> Params => parameters;
    public bool NeedsApproval => needsApproval;
    public Task<string> RunAsync(IReadOnlyDictionary<string, string> args, ToolContext context) => run(args, context);
}

/// <summary>The tools one agent may use, and the text that describes them to the model.</summary>
public sealed class ToolBox(IEnumerable<ITool> tools)
{
    private readonly List<ITool> _tools = tools.ToList();

    /// <summary>The tool with this name, or null.</summary>
    public ITool? Find(string name) => _tools.FirstOrDefault(t => t.Name == name);

    public IReadOnlyList<string> Names() => _tools.Select(t => t.Name).ToList();

    /// <summary>One line per tool, for the system prompt.</summary>
    public string Describe()
    {
        var sb = new System.Text.StringBuilder();
        foreach (ITool t in _tools)
        {
            sb.Append("- ").Append(t.Name).Append('(').Append(string.Join(", ", t.Params)).Append("): ").Append(t.Description);
            if (t.NeedsApproval) sb.Append(" A person must approve it first.");
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd();
    }
}
