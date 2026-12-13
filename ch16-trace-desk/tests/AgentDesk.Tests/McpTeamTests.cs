namespace AgentDesk.Tests;

/// <summary>The team of chapter 12, with the ticket tools coming from an MCP server instead of from the program.</summary>
public class McpTeamTests
{
    private const string RouteTickets = "{\"route\": \"tickets\"}";
    private const string Lookup = "{\"tool\": \"lookup_ticket\", \"args\": {\"id\": \"T-1001\"}}";
    private const string Create = "{\"tool\": \"create_ticket\", \"args\": {\"subject\": \"SSO login fails\"}}";
    private static readonly Prompts TestPrompts = new(
        "Route.\n{{routes}}", "Plan. At most {{max}}.\n{{specialists}}", "Write the answer.", "You are {{name}}. {{role}}\n{{tools}}");

    private readonly TicketBook _book = new([new TicketBook.Ticket("T-1001", "acme", "SSO login fails with error SSO-102", "open")]);

    private async Task<Team> MakeTeam(IChat chat, IApprover approver)
    {
        var client = new McpClient(new LoopbackTransport(new McpServer("fjordline-tickets",
            new ToolBox([Tools.LookupTicket(_book), Tools.CreateTicket(_book)]), new ToolContext("acme", "mcp"))), 1000);
        McpTools.Connected c = await McpTools.ConnectAsync(client, McpPolicy.Of("lookup_ticket,create_ticket", "lookup_ticket", 300), new HashSet<string> { "ask_kb" });
        var kb = new Specialist("kb", "Answers product questions.",
            new ToolBox([new FuncTool("ask_kb", "Answers product questions.", ["question"], false, (_, _) => Task.FromResult("unused"))]));
        var tickets = new Specialist("tickets", "Looks up and opens tickets.", new ToolBox(c.Tools));
        return new Team(chat, [kb, tickets], approver, new InMemoryCheckpoints(), new AgentSettings(6, 2, 1500), new TeamSettings(4), TestPrompts);
    }

    [Fact]
    public async Task ASpecialistAnswersWithDataFromTheMcpServer()
    {
        var chat = new ScriptedChat(RouteTickets, Lookup, "{\"final\": \"T-1001 is open.\"}");

        TeamResult r = await (await MakeTeam(chat, FuncApprover.Always)).AnswerAsync("acme", "r1", "Status of T-1001?");

        Assert.Equal(TeamStatus.Done, r.Status);
        StepRecord step = r.Outcomes[0].Result.Steps[0];
        Assert.Equal("tool", step.Kind);
        Assert.Equal("T-1001: SSO login fails with error SSO-102 (status: open)", step.Observation);
    }

    [Fact]
    public async Task TheSpecialistSeesTheRemoteToolsAndTheApprovalFlagInItsInstructions()
    {
        var chat = new ScriptedChat(RouteTickets, "{\"final\": \"ok\"}");

        await (await MakeTeam(chat, FuncApprover.Always)).AnswerAsync("acme", "r1", "Hello");

        string system = chat.Sent[1][0].Text;
        Assert.Contains("- lookup_ticket(id):", system);
        Assert.Contains("- create_ticket(subject):", system);
        Assert.Contains("A person must approve it first.", system);
        Assert.DoesNotContain("ask_kb", system);
    }

    [Fact]
    public async Task AChangeOnTheServerStillWaitsForAPersonAndNothingReachesTheServerBeforeThat()
    {
        var chat = new ScriptedChat(RouteTickets, Create);

        TeamResult r = await (await MakeTeam(chat, FuncApprover.Later)).AnswerAsync("acme", "r1", "Open a ticket");

        Assert.Equal(TeamStatus.Stopped, r.Status);
        Assert.Contains("WAITING", r.Text);
        Assert.Equal(1, _book.Count("acme"));
    }

    [Fact]
    public async Task AnApprovedChangeIsMadeOnTheServer()
    {
        var chat = new ScriptedChat(RouteTickets, Create, "{\"final\": \"Opened.\"}");

        TeamResult r = await (await MakeTeam(chat, FuncApprover.Always)).AnswerAsync("acme", "r1", "Open a ticket");

        Assert.Equal(TeamStatus.Done, r.Status);
        Assert.Equal(2, _book.Count("acme"));
        Assert.StartsWith("Created T-5000", r.Outcomes[0].Result.Steps[0].Observation);
    }

    [Fact]
    public async Task ADeniedChangeNeverReachesTheServer()
    {
        var chat = new ScriptedChat(RouteTickets, Create, "{\"final\": \"A person did not approve it.\"}");

        await (await MakeTeam(chat, FuncApprover.Never)).AnswerAsync("acme", "r1", "Open a ticket");

        Assert.Equal(1, _book.Count("acme"));
    }
}
