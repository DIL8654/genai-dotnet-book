using Microsoft.Extensions.AI;

namespace TriageDesk.Tests;

public class ReplyDrafterTests
{
    private static readonly Triage Sample = new("billing", "normal", "Invoice is wrong.", true, "c-1003");

    [Fact]
    public async Task AnswersDirectlyWhenNoToolIsNeeded()
    {
        var model = ScriptedChatClient.Text("Thanks, we are looking into it.");
        var tools = new TicketTools();

        string draft = await new ReplyDrafter(model, tools, "tool-model", 5).DraftAsync("Hi", Sample);

        Assert.Equal("Thanks, we are looking into it.", draft);
        Assert.Empty(tools.Calls);
        Assert.Equal("tool-model", model.LastOptions!.ModelId);
    }

    [Fact]
    public async Task RunsTheRequestedToolAndGivesTheResultBack()
    {
        var model = new ScriptedChatClient(
            ScriptedChatClient.ToolCall("call-1", "GetPlan", "c-1003"),
            new ChatMessage(ChatRole.Assistant, "Your Enterprise plan has a payment overdue."));
        var tools = new TicketTools();

        string draft = await new ReplyDrafter(model, tools, "m", 5).DraftAsync("Hi", Sample);

        Assert.Equal("Your Enterprise plan has a payment overdue.", draft);
        Assert.Equal(["GetPlan(c-1003)"], tools.Calls.ToArray());

        // The second call to the model carried the tool result.
        FunctionResultContent result = model.Calls[1]
            .SelectMany(m => m.Contents).OfType<FunctionResultContent>().Single();
        Assert.Equal("call-1", result.CallId);
        Assert.Contains("payment overdue", result.Result?.ToString());
    }

    [Fact]
    public async Task AnswersAnInventedToolWithAnErrorInsteadOfRunningAnything()
    {
        var model = new ScriptedChatClient(
            ScriptedChatClient.ToolCall("call-1", "DeleteCustomer", "c-1003"),
            new ChatMessage(ChatRole.Assistant, "Sorry, I cannot do that."));
        var tools = new TicketTools();

        await new ReplyDrafter(model, tools, "m", 5).DraftAsync("Hi", Sample);

        FunctionResultContent result = model.Calls[1]
            .SelectMany(m => m.Contents).OfType<FunctionResultContent>().Single();
        Assert.Equal("Error: there is no tool called DeleteCustomer.", result.Result?.ToString());
        Assert.Empty(tools.Calls);
    }

    [Fact]
    public async Task StopsAModelThatNeverStopsAskingForTools()
    {
        var model = new ScriptedChatClient(ScriptedChatClient.ToolCall("call-1", "GetPlan", "c-1001")); // repeats forever
        var drafter = new ReplyDrafter(model, new TicketTools(), "m", 3);

        await Assert.ThrowsAsync<StepLimitException>(() => drafter.DraftAsync("Hi", Sample));

        Assert.Equal(4, model.Calls.Count); // 3 allowed steps, then the 4th request for a tool is refused
    }
}
