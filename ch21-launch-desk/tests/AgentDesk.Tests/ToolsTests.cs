namespace AgentDesk.Tests;

public class ToolsTests
{
    private static TicketBook Book() => new([
        new TicketBook.Ticket("T-1001", "acme", "SSO login fails", "open"),
        new TicketBook.Ticket("T-2001", "globex", "Domain not verified", "open"),
    ]);

    private static readonly ToolContext Acme = new("acme", "r1");

    private static Dictionary<string, string> A(string key, string value) => new() { [key] = value };

    [Fact]
    public async Task LookupShowsATicketOfTheSameTenant() =>
        Assert.Equal("T-1001: SSO login fails (status: open)", await Tools.LookupTicket(Book()).RunAsync(A("id", "T-1001"), Acme));

    [Fact]
    public async Task LookupNeverShowsATicketOfAnotherTenant() =>
        Assert.Equal("No ticket T-2001 for this customer.", await Tools.LookupTicket(Book()).RunAsync(A("id", "T-2001"), Acme));

    [Fact]
    public async Task LookupIgnoresCaseAndSpaces() =>
        Assert.Contains("SSO login fails", await Tools.LookupTicket(Book()).RunAsync(A("id", " t-1001 "), Acme));

    [Fact]
    public async Task AMissingArgumentIsAnError()
    {
        var e1 = await Assert.ThrowsAsync<ArgumentException>(() => Tools.LookupTicket(Book()).RunAsync(new Dictionary<string, string>(), Acme));
        Assert.Contains("missing argument \"id\"", e1.Message);
        var e2 = await Assert.ThrowsAsync<ArgumentException>(() => Tools.CreateTicket(Book()).RunAsync(A("subject", " "), Acme));
        Assert.Contains("subject", e2.Message);
    }

    [Fact]
    public void CreateTicketNeedsApprovalAndLookupDoesNot()
    {
        Assert.True(Tools.CreateTicket(Book()).NeedsApproval);
        Assert.False(Tools.LookupTicket(Book()).NeedsApproval);
    }

    [Fact]
    public async Task CreateTicketOpensANewTicketForTheTenant()
    {
        TicketBook book = Book();

        string result = await Tools.CreateTicket(book).RunAsync(A("subject", "Export is slow"), Acme);

        Assert.Equal("Created T-5000: Export is slow (status: open)", result);
        Assert.Equal(2, book.Count("acme"));
        Assert.Equal(1, book.Count("globex"));
        Assert.NotNull(book.Find("acme", "T-5000"));
    }

    [Fact]
    public void TheToolBoxDescribesEveryToolAndMarksTheOnesThatNeedApproval()
    {
        TicketBook book = Book();
        var box = new ToolBox([Tools.LookupTicket(book), Tools.CreateTicket(book)]);

        Assert.Equal(new[] { "lookup_ticket", "create_ticket" }, box.Names().ToArray());
        Assert.Contains("- lookup_ticket(id):", box.Describe());
        Assert.Contains("- create_ticket(subject):", box.Describe());
        Assert.Contains("A person must approve it first.", box.Describe());
        Assert.Null(box.Find("nope"));
    }
}
