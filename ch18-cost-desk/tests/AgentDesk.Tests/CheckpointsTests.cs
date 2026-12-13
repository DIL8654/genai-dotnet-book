namespace AgentDesk.Tests;

public class CheckpointsTests
{
    private static RunState Sample() => new("run-1", "acme", "What's \"SSO-102\"?\nPlease",
    [
        new StepRecord(1, "tool", "{\"tool\":\"lookup_ticket\"}", "lookup_ticket",
            new Dictionary<string, string> { ["id"] = "T-1001" }, "T-1001: SSO login fails\n(status: open) \\ ø"),
        new StepRecord(2, "pending", "{\"tool\":\"create_ticket\"}", "create_ticket",
            new Dictionary<string, string> { ["subject"] = "Tab\there" }, ""),
    ]);

    private static string NewFolder() => Path.Combine(Path.GetTempPath(), "runs-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ARunSurvivesAWriteAndARead()
    {
        var store = new FileCheckpoints(NewFolder());

        store.Save(Sample());
        RunState back = store.Load("run-1")!;

        RunState expected = Sample();
        Assert.Equal(expected.RunId, back.RunId);
        Assert.Equal(expected.Tenant, back.Tenant);
        Assert.Equal(expected.Question, back.Question);
        Assert.Equal(2, back.Steps.Count);
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(expected.Steps[i].N, back.Steps[i].N);
            Assert.Equal(expected.Steps[i].Kind, back.Steps[i].Kind);
            Assert.Equal(expected.Steps[i].Raw, back.Steps[i].Raw);
            Assert.Equal(expected.Steps[i].Tool, back.Steps[i].Tool);
            Assert.True(ArgMaps.Same(expected.Steps[i].Args, back.Steps[i].Args));
            Assert.Equal(expected.Steps[i].Observation, back.Steps[i].Observation);
        }
    }

    [Fact]
    public void SavingAgainReplacesTheOldRun()
    {
        var store = new FileCheckpoints(NewFolder());
        store.Save(Sample());

        store.Save(new RunState("run-1", "acme", "q", []));

        Assert.Empty(store.Load("run-1")!.Steps);
    }

    [Fact]
    public void AMissingRunIsNull()
    {
        Assert.Null(new FileCheckpoints(NewFolder()).Load("nope"));
        Assert.Null(new InMemoryCheckpoints().Load("nope"));
    }

    [Fact]
    public void ARunIdCannotEscapeTheFolder()
    {
        var store = new FileCheckpoints(NewFolder());

        var e = Assert.Throws<ArgumentException>(() => store.Load("../secret"));
        Assert.Contains("run id may only have", e.Message);
    }

    [Fact]
    public void InMemoryKeepsTheLatestSave()
    {
        var store = new InMemoryCheckpoints();
        store.Save(Sample());

        Assert.Equal(2, store.Load("run-1")!.Steps.Count);
    }
}
