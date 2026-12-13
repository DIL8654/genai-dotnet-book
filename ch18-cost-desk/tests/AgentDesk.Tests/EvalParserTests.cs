using System.Runtime.CompilerServices;

namespace AgentDesk.Tests;

public class EvalParserTests
{
    private static string Samples([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "samples"));

    [Fact]
    public void AFullLineBecomesACase()
    {
        string line = "{\"id\":\"a\",\"tenant\":\"acme\",\"question\":\"Q?\",\"tags\":[\"kb\",\"x\"],\"route\":\"kb\",\"status\":\"DONE\","
            + "\"must_contain\":[\"one\"],\"must_not_contain\":[\"two\"],\"tools_called\":[\"t1\"],\"tools_not_called\":[\"t2\"],\"reference\":\"R\"}";

        EvalCase c = EvalParser.Parse(line)[0];

        Assert.Equal("a", c.Id);
        Assert.Equal("acme", c.Tenant);
        Assert.Equal("Q?", c.Question);
        Assert.Equal(new[] {"kb", "x"}, c.Tags);
        Assert.Equal("kb", c.Route);
        Assert.Equal("DONE", c.Status);
        Assert.Equal(new[] {"one"}, c.MustContain);
        Assert.Equal(new[] {"two"}, c.MustNotContain);
        Assert.Equal(new[] {"t1"}, c.ToolsCalled);
        Assert.Equal(new[] {"t2"}, c.ToolsNotCalled);
        Assert.Equal("R", c.Reference);
    }

    [Fact]
    public void OnlyTheThreeRequiredKeysAreNeeded()
    {
        EvalCase c = EvalParser.Parse("{\"id\":\"a\",\"tenant\":\"acme\",\"question\":\"Q\"}")[0];

        Assert.Null(c.Route);
        Assert.Null(c.Status);
        Assert.Null(c.Reference);
        Assert.Empty(c.Tags);
        Assert.Empty(c.MustContain);
    }

    [Fact]
    public void EmptyLinesAndCommentsAreSkipped()
    {
        string text = "# comment\n\n{\"id\":\"a\",\"tenant\":\"t\",\"question\":\"q\"}\n   \n{\"id\":\"b\",\"tenant\":\"t\",\"question\":\"q\"}\n";

        Assert.Equal(new[] {"a", "b"}, EvalParser.Parse(text).Select(c => c.Id));
    }

    [Fact]
    public void AnUnknownKeyIsAnErrorBecauseATypoWouldTurnACheckOff()
    {
        var e = Assert.Throws<ArgumentException>(() =>
            EvalParser.Parse("{\"id\":\"a\",\"tenant\":\"t\",\"question\":\"q\",\"must_contian\":[\"x\"]}"));
        Assert.Contains("line 1", e.Message);
        Assert.Contains("unknown key \"must_contian\"", e.Message);
    }

    [Fact]
    public void AMissingRequiredKeyIsAnError()
    {
        var e = Assert.Throws<ArgumentException>(() => EvalParser.Parse("{\"id\":\"a\",\"question\":\"q\"}"));
        Assert.Contains("\"tenant\" is required", e.Message);
    }

    [Fact]
    public void ARepeatedIdIsAnErrorWithTheLineNumber()
    {
        string text = "{\"id\":\"a\",\"tenant\":\"t\",\"question\":\"q\"}\n{\"id\":\"a\",\"tenant\":\"t\",\"question\":\"q\"}";

        var e = Assert.Throws<ArgumentException>(() => EvalParser.Parse(text));
        Assert.Contains("line 2", e.Message);
        Assert.Contains("used twice", e.Message);
    }

    [Fact]
    public void TextThatIsNotJsonIsAnErrorWithTheLineNumber()
    {
        var e = Assert.Throws<ArgumentException>(() => EvalParser.Parse("# ok\nnot json"));
        Assert.Contains("line 2", e.Message);
        Assert.Contains("not valid JSON", e.Message);
    }

    [Fact]
    public void AListThatHoldsANonTextIsAnError()
    {
        var e1 = Assert.Throws<ArgumentException>(() => EvalParser.Parse("{\"id\":\"a\",\"tenant\":\"t\",\"question\":\"q\",\"tags\":[1]}"));
        Assert.Contains("\"tags\" must be a list of texts", e1.Message);
        var e2 = Assert.Throws<ArgumentException>(() => EvalParser.Parse("{\"id\":\"a\",\"tenant\":\"t\",\"question\":\"q\",\"tags\":\"kb\"}"));
        Assert.Contains("\"tags\" must be a list of texts", e2.Message);
    }

    [Fact]
    public void AnEmptyTextIsAnError()
    {
        var e = Assert.Throws<ArgumentException>(() => EvalParser.Parse("{\"id\":\" \",\"tenant\":\"t\",\"question\":\"q\"}"));
        Assert.Contains("\"id\" must be a text", e.Message);
    }

    [Fact]
    public void ALineThatIsNotAnObjectIsAnError()
    {
        var e = Assert.Throws<ArgumentException>(() => EvalParser.Parse("[1,2]"));
        Assert.Contains("expected a JSON object", e.Message);
    }

    [Fact]
    public void TheSampleSetIsValidAndHasUniqueIds()
    {
        List<EvalCase> cases = EvalParser.Parse(File.ReadAllText(Path.Combine(Samples(), "evals", "helpdesk.jsonl")));

        Assert.True(cases.Count >= 8);
        Assert.Equal(cases.Count, cases.Select(c => c.Id).Distinct().Count());
        Assert.Contains("acme", cases.Select(c => c.Tenant));
        Assert.Contains("globex", cases.Select(c => c.Tenant));
    }
}
