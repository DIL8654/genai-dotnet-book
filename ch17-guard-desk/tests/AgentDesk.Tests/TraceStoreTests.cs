namespace AgentDesk.Tests;

public class TraceStoreTests
{
    internal static Trace Make(string id, string status) => new(id, "acme", "What is T-1001?", "tickets", status, 1_797_000_000_000L, 1_797_000_004_210L,
    [
        new Span(0, -1, "run", "acme", 1_797_000_000_000L, 1_797_000_004_210L, "ok", new Dictionary<string, string>()),
        new Span(1, 0, "model", "chat", 1_797_000_000_010L, 1_797_000_000_830L, "ok",
            new Dictionary<string, string> { ["tokens_in"] = "250", ["tokens_out"] = "40" }),
        new Span(2, 0, "tool", "lookup_ticket", 1_797_000_000_900L, 1_797_000_000_903L, "error",
            new Dictionary<string, string> { ["args"] = "id=T-1001", ["error"] = "ArgumentException: say \"why\"\nplease" }),
    ]);

    internal static string NewDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "traces-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void ATraceSurvivesTheRoundTripThroughJson()
    {
        Trace t = Make("run-1", "DONE");

        Trace back = TraceStore.FromJson(TraceStore.ToJson(t));

        Assert.Equal(TraceStore.ToJson(t), TraceStore.ToJson(back));
        Assert.Equal("run-1", back.Id);
        Assert.Equal(1_797_000_004_210L, back.EndMs);
        Assert.Equal(3, back.Spans.Count);
        Assert.Equal("ArgumentException: say \"why\"\nplease", back.Spans[2].Attrs["error"]);
        Assert.Equal(250L, back.Spans[1].Num("tokens_in"));
    }

    [Fact]
    public void ATraceIsOneLineEvenWhenATextHasQuotesAndNewLines() =>
        Assert.DoesNotContain("\n", TraceStore.ToJson(Make("run-1", "DONE")));

    [Fact]
    public void AppendAddsOneLinePerTraceAndReadAllReadsThemInOrder()
    {
        string file = Path.Combine(NewDir(), "nested", "traces.jsonl");

        TraceStore.Append(file, Make("run-1", "DONE"));
        TraceStore.Append(file, Make("run-2", "FAILED"));

        List<Trace> all = TraceStore.ReadAll(file);
        Assert.Equal(2, all.Count);
        Assert.Equal("run-1", all[0].Id);
        Assert.Equal("FAILED", all[1].Status);
        Assert.Equal(2, File.ReadAllLines(file).Length);
    }

    [Fact]
    public void AFileThatDoesNotExistHasNoTraces() =>
        Assert.Empty(TraceStore.ReadAll(Path.Combine(NewDir(), "none.jsonl")));

    [Fact]
    public void ABrokenLineIsReportedWithItsNumber()
    {
        string file = Path.Combine(NewDir(), "traces.jsonl");
        File.WriteAllText(file, TraceStore.ToJson(Make("run-1", "DONE")) + "\n\nthis is not json\n");

        var e = Assert.Throws<ArgumentException>(() => TraceStore.ReadAll(file));

        Assert.Contains("line 3", e.Message);
    }

    [Fact]
    public void FindReturnsTheNewestForLast()
    {
        var all = new List<Trace> { Make("run-1", "DONE"), Make("run-2", "DONE") };

        Assert.Equal("run-2", TraceStore.Find(all, "last").Id);
    }

    [Fact]
    public void FindTakesAnExactIdOrTheNewestRunThatStartsWithTheText()
    {
        var all = new List<Trace> { Make("eval-kb-1", "DONE"), Make("eval-kb-2", "DONE"), Make("run-9", "DONE") };

        Assert.Equal("run-9", TraceStore.Find(all, "run-9").Id);
        Assert.Equal("eval-kb-2", TraceStore.Find(all, "eval-kb").Id);
    }

    [Fact]
    public void AWrongIdIsOneClearMessageThatListsTheNewestIds()
    {
        var all = new List<Trace> { Make("run-1", "DONE"), Make("run-2", "DONE") };

        var e = Assert.Throws<ArgumentException>(() => TraceStore.Find(all, "RUN-1"));

        Assert.Contains("no trace with id RUN-1", e.Message);
        Assert.Contains("run-1, run-2", e.Message);
    }

    [Fact]
    public void WhenThereAreNoTracesTheMessageSaysToRunTheTeamFirst()
    {
        var e = Assert.Throws<ArgumentException>(() => TraceStore.Find(new List<Trace>(), "last"));

        Assert.Contains("run the team once first", e.Message);
    }
}
