namespace AgentDesk.Tests;

public class RouterTests
{
    private const string Template = "Routes:\n{{routes}}\nReply with JSON.";

    private static Dictionary<string, Specialist> Members() => new()
    {
        ["kb"] = new Specialist("kb", "Answers product questions.", new ToolBox([])),
        ["tickets"] = new Specialist("tickets", "Looks up and opens tickets.", new ToolBox([])),
    };

    private static Router MakeRouter(ScriptedChat chat) => new(chat, Template, Members());

    [Fact]
    public async Task PicksASpecialist() =>
        Assert.Equal("tickets", await MakeRouter(new ScriptedChat("{\"route\": \"tickets\"}")).RouteAsync("Status of T-1001?"));

    [Fact]
    public async Task PicksPlanAndNone()
    {
        Assert.Equal("plan", await MakeRouter(new ScriptedChat("{\"route\": \"plan\"}")).RouteAsync("q"));
        Assert.Equal("none", await MakeRouter(new ScriptedChat("{\"route\": \"none\"}")).RouteAsync("q"));
    }

    [Fact]
    public async Task IgnoresCaseSpacesAndTextAroundTheJson() =>
        Assert.Equal("kb", await MakeRouter(new ScriptedChat("Sure! ```{\"route\": \" KB \"}```")).RouteAsync("q"));

    [Fact]
    public async Task ARouteThatDoesNotExistFallsBackToPlan() =>
        Assert.Equal("plan", await MakeRouter(new ScriptedChat("{\"route\": \"billing\"}")).RouteAsync("q"));

    [Fact]
    public async Task AReplyThatCannotBeReadFallsBackToPlan()
    {
        Assert.Equal("plan", await MakeRouter(new ScriptedChat("I would say tickets.")).RouteAsync("q"));
        Assert.Equal("plan", await MakeRouter(new ScriptedChat("{\"route\": ")).RouteAsync("q"));
        Assert.Equal("plan", await MakeRouter(new ScriptedChat("{\"where\": \"kb\"}")).RouteAsync("q"));
    }

    [Fact]
    public async Task TheModelSeesOneLinePerSpecialistAndTheQuestion()
    {
        var chat = new ScriptedChat("{\"route\": \"kb\"}");

        await MakeRouter(chat).RouteAsync("How do I reset SSO?");

        IReadOnlyList<Turn> sent = chat.Sent[0];
        Assert.Equal(2, sent.Count);
        Assert.Contains("- kb: Answers product questions.", sent[0].Text);
        Assert.Contains("- tickets: Looks up and opens tickets.", sent[0].Text);
        Assert.DoesNotContain("{{routes}}", sent[0].Text);
        Assert.Equal("How do I reset SSO?", sent[1].Text);
    }

    [Fact]
    public async Task AFailingModelIsLeftToTheCaller()
    {
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => MakeRouter(new ScriptedChat(0, "x")).RouteAsync("q"));

        Assert.Contains("connection refused", e.Message);
    }
}
