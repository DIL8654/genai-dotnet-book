using System.Text.RegularExpressions;
using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// Where a run is saved after every step. If the program stops, or waits for a person, the run can be loaded and
/// continued. In a product this is a database table. Here it is a folder of small JSON files.
/// </summary>
public interface ICheckpoints
{
    void Save(RunState state);

    /// <summary>The saved run, or null if there is none with this id.</summary>
    RunState? Load(string runId);
}

/// <summary>Keeps runs in memory. For tests.</summary>
public sealed class InMemoryCheckpoints : ICheckpoints
{
    private readonly Dictionary<string, RunState> _runs = [];

    public void Save(RunState state) => _runs[state.RunId] = state;

    public RunState? Load(string runId) => _runs.GetValueOrDefault(runId);
}

/// <summary>One file per run: <c>folder/runId.json</c>.</summary>
public sealed partial class FileCheckpoints(string folder) : ICheckpoints
{
    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex SafeId();

    private string FileFor(string runId) =>
        SafeId().IsMatch(runId)
            ? Path.Combine(folder, runId + ".json")
            : throw new ArgumentException("run id may only have letters, digits, dot, dash and underscore");

    public void Save(RunState state)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(FileFor(state.RunId), JsonSerializer.Serialize(state));
    }

    public RunState? Load(string runId)
    {
        string file = FileFor(runId);
        return File.Exists(file) ? JsonSerializer.Deserialize<RunState>(File.ReadAllText(file)) : null;
    }
}
