namespace AgentDesk.Tests;

public class ChatCacheTests
{
    private static string NewFile() => Path.Combine(TraceStoreTests.NewDir(), "c.jsonl");

    [Fact]
    public void AnAnswerThatWasPutIsGivenBack()
    {
        var c = new ChatCache(10, 1000, () => 0, null);
        Assert.Null(c.Get("k"));
        c.Put("k", "answer");
        Assert.Equal("answer", c.Get("k"));
        Assert.Equal(1, c.Size);
    }

    [Fact]
    public void AnAnswerOlderThanTheTimeToLiveIsNotGiven()
    {
        long now = 0;
        var c = new ChatCache(10, 1000, () => now, null);
        c.Put("k", "a");
        now = 999;
        Assert.NotNull(c.Get("k"));
        now = 1000;
        Assert.Null(c.Get("k"));
        Assert.Equal(0, c.Size);
    }

    [Fact]
    public void TheAnswerUsedLongestAgoGoesFirst()
    {
        var c = new ChatCache(2, 1000, () => 0, null);
        c.Put("a", "1");
        c.Put("b", "2");
        c.Get("a");
        c.Put("c", "3");
        Assert.Null(c.Get("b"));
        Assert.NotNull(c.Get("a"));
        Assert.NotNull(c.Get("c"));
    }

    [Fact]
    public void ANewAnswerForTheSameKeyReplacesTheOldOne()
    {
        var c = new ChatCache(2, 1000, () => 0, null);
        c.Put("a", "1");
        c.Put("a", "2");
        Assert.Equal("2", c.Get("a"));
        Assert.Equal(1, c.Size);
    }

    [Fact]
    public void AnswersLiveFromOneRunToTheNextThroughTheFile()
    {
        string file = NewFile();
        new ChatCache(10, 1000, () => 5, file).Put("k", "line one\nline \"two\"");

        var again = new ChatCache(10, 1000, () => 6, file);

        Assert.Equal("line one\nline \"two\"", again.Get("k"));
    }

    [Fact]
    public void AnExpiredAnswerIsNotLoadedAndABrokenLineIsSkipped()
    {
        string file = NewFile();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "{\"k\":\"old\",\"t\":0,\"v\":\"x\"}\nnot json\n{\"k\":\"new\",\"t\":900,\"v\":\"y\"}\n");

        var c = new ChatCache(10, 1000, () => 1500, file);

        Assert.Null(c.Get("old"));
        Assert.Equal("y", c.Get("new"));
    }

    [Fact]
    public void TheLoadedCacheKeepsOnlyTheNewestAnswersThatFit()
    {
        string file = NewFile();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "{\"k\":\"a\",\"t\":1,\"v\":\"1\"}\n{\"k\":\"b\",\"t\":2,\"v\":\"2\"}\n{\"k\":\"c\",\"t\":3,\"v\":\"3\"}\n");

        var c = new ChatCache(2, 1000, () => 10, file);

        Assert.Equal(2, c.Size);
        Assert.Null(c.Get("a"));
    }

    [Fact]
    public void AFileThatCannotBeWrittenOnlyWarns()
    {
        string dir = TraceStoreTests.NewDir();
        var c = new ChatCache(10, 1000, () => 0, dir);
        c.Put("k", "v");
        Assert.Equal("v", c.Get("k"));
    }
}
