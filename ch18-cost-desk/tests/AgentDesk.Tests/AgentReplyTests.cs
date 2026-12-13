namespace AgentDesk.Tests;

public class AgentReplyTests
{
    private static AgentAction.CallTool Call(string reply) => Assert.IsType<AgentAction.CallTool>(AgentReply.Parse(reply));

    [Fact]
    public void ReadsAToolCall()
    {
        AgentAction.CallTool call = Call("{\"tool\": \"lookup_ticket\", \"args\": {\"id\": \"T-1001\"}}");

        Assert.Equal("lookup_ticket", call.Tool);
        Assert.Single(call.Args);
        Assert.Equal("T-1001", call.Args["id"]);
    }

    [Fact]
    public void ReadsAFinalAnswer() =>
        Assert.Equal("Open a new ticket.", Assert.IsType<AgentAction.Finish>(AgentReply.Parse("{\"final\": \"Open a new ticket.\"}")).Text);

    [Fact]
    public void FindsTheJsonInsideACodeFenceAndAroundText() =>
        Assert.Equal("Done.", Assert.IsType<AgentAction.Finish>(
            AgentReply.Parse("Sure! Here is my step:\n```json\n{\"final\": \"Done.\"}\n```\nHope that helps.")).Text);

    [Fact]
    public void AToolCallWithoutArgsHasEmptyArgs() => Assert.Empty(Call("{\"tool\": \"ping\"}").Args);

    [Fact]
    public void NumbersInArgsBecomeText()
    {
        AgentAction.CallTool call = Call("{\"tool\": \"t\", \"args\": {\"n\": 5, \"ratio\": 0.5}}");

        Assert.Equal("5", call.Args["n"]);
        Assert.Equal("0.5", call.Args["ratio"]);
    }

    [Fact]
    public void TextWithNoJsonIsInvalid() =>
        Assert.IsType<AgentAction.Invalid>(AgentReply.Parse("I think we should check the ticket."));

    [Fact]
    public void BrokenJsonIsInvalid()
    {
        Assert.IsType<AgentAction.Invalid>(AgentReply.Parse("{\"tool\": "));
        Assert.IsType<AgentAction.Invalid>(AgentReply.Parse("{\"tool\": \"x\",, }"));
    }

    [Fact]
    public void AnObjectWithNeitherToolNorFinalIsInvalid() =>
        Assert.IsType<AgentAction.Invalid>(AgentReply.Parse("{\"answer\": \"hi\"}"));

    [Fact]
    public void AnEmptyReplyIsInvalid()
    {
        Assert.IsType<AgentAction.Invalid>(AgentReply.Parse(""));
        Assert.IsType<AgentAction.Invalid>(AgentReply.Parse(null));
    }
}
