using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// What a team needs to carry on with a plan after it stopped: the question, the plan, and the text each finished step gave.
/// The next step to run is the one after the finished ones. Each step's own run is saved as before, by its run id.
/// </summary>
public sealed record TeamState(string RunId, string Tenant, string Question, IReadOnlyList<PlanStep> Steps, IReadOnlyList<string> Results);

/// <summary>Where team states are kept, so that a plan can carry on after a stop. In a product this is a table. Here it is a folder of files.</summary>
public interface ITeamStates
{
    void Save(TeamState state);

    /// <summary>The saved state, or null.</summary>
    TeamState? Load(string runId);
}

public sealed class InMemoryTeamStates : ITeamStates
{
    private readonly Dictionary<string, TeamState> _states = new();

    public void Save(TeamState state) => _states[state.RunId] = state;

    public TeamState? Load(string runId) => _states.GetValueOrDefault(runId);
}

/// <summary>One file per team run: <c>folder/runId.team.json</c>.</summary>
public sealed class FileTeamStates(string folder) : ITeamStates
{
    private string FileFor(string runId)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(runId, @"\A[A-Za-z0-9._-]+\z"))
            throw new ArgumentException("run id may only have letters, digits, dot, dash and underscore");
        return Path.Combine(folder, runId + ".team.json");
    }

    public void Save(TeamState state)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(FileFor(state.RunId), JsonSerializer.Serialize(state));
    }

    public TeamState? Load(string runId)
    {
        string file = FileFor(runId);
        return File.Exists(file) ? JsonSerializer.Deserialize<TeamState>(File.ReadAllText(file)) : null;
    }
}
