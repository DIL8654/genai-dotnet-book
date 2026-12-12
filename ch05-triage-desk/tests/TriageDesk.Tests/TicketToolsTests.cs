namespace TriageDesk.Tests;

public class TicketToolsTests
{
    [Fact]
    public void ReturnsThePlanForAKnownCustomer()
    {
        string plan = new TicketTools().GetPlan("c-1003");

        Assert.Contains("Enterprise", plan);
        Assert.Contains("payment overdue", plan);
    }

    [Fact]
    public void ListsOpenTickets()
    {
        Assert.Contains("T-502 (urgent)", new TicketTools().ListOpenTickets("c-1003"));
        Assert.Equal("No open tickets for c-1002.", new TicketTools().ListOpenTickets("c-1002"));
    }

    [Fact]
    public void AnswersBadInputWithAMessageInsteadOfAnException()
    {
        var tools = new TicketTools();

        Assert.Equal("Error: customerId must look like c-1234.", tools.GetPlan("1001"));
        Assert.StartsWith("Error:", tools.GetPlan(null!));
        Assert.Equal("Error: no customer c-9999.", tools.GetPlan("c-9999"));
    }

    [Fact]
    public void KeepsAnAuditTrailOfEveryCall()
    {
        var tools = new TicketTools();
        tools.GetPlan("c-1001");
        tools.ListOpenTickets("c-1001");

        Assert.Equal(["GetPlan(c-1001)", "ListOpenTickets(c-1001)"], tools.Calls.ToArray());
    }

    [Fact]
    public void OffersExactlyTwoToolsToTheModel() =>
        Assert.Equal(["GetPlan", "ListOpenTickets"], new TicketTools().AsFunctions().Select(f => f.Name).ToArray());
}
