namespace AgentDesk.Tests;

public class TeamObserverTests
{
    private static StepRecord Tool(int n, string name) => new(n, "tool", "raw", name, new Dictionary<string, string>(), "obs");

    private static StepRecord Kind(int n, string kind) => new(n, kind, "raw", "", new Dictionary<string, string>(), "");

    [Fact]
    public void TheRouteTheStatusAndTheTextAreCopied()
    {
        Observed o = TeamObserver.Observe(new TeamResult(TeamStatus.Refused, "not for us", "none", null, []));

        Assert.Equal("none", o.Route);
        Assert.Equal("REFUSED", o.Status);
        Assert.Equal("not for us", o.Text);
        Assert.Empty(o.Tools!);
    }

    [Fact]
    public void OnlyToolStepsCountAndTheyKeepTheirOrderAcrossSpecialists()
    {
        var first = new AgentResult(AgentStatus.Done, "a", [Tool(1, "lookup_ticket"), Kind(2, "final")]);
        var second = new AgentResult(AgentStatus.Done, "b", [Kind(1, "invalid"), Tool(2, "ask_kb"), Tool(3, "ask_kb")]);
        var r = new TeamResult(TeamStatus.Done, "ok", "plan", null,
            [new TeamOutcome("tickets", "t1", "run-1-1-tickets", first), new TeamOutcome("kb", "t2", "run-1-2-kb", second)]);

        Assert.Equal(new[] { "lookup_ticket", "ask_kb", "ask_kb" }, TeamObserver.Observe(r).Tools);
    }

    [Fact]
    public void AStatusWithTwoWordsGetsAnUnderscoreLikeInTheJavaBook()
    {
        Assert.Equal("OVER_BUDGET", TeamObserver.Observe(new TeamResult(TeamStatus.OverBudget, "x", "plan", null, [])).Status);
        Assert.Equal("BAD_PLAN", TeamObserver.Observe(new TeamResult(TeamStatus.BadPlan, "x", "plan", null, [])).Status);
    }

    [Fact]
    public void AStoppedRunKeepsItsStatusName()
    {
        var waiting = new AgentResult(AgentStatus.Waiting, "w", [Kind(1, "pending")]);
        var r = new TeamResult(TeamStatus.Stopped, "stopped", "tickets", null, [new TeamOutcome("tickets", "t", "run-1-1-tickets", waiting)]);

        Assert.Equal("STOPPED", TeamObserver.Observe(r).Status);
    }
}
