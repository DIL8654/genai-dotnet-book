using System.Runtime.CompilerServices;

namespace AgentDesk.Tests;

public class AgentSamplesTests
{
    private static string Samples([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "samples"));

    [Fact]
    public void TheAgentInstructionsHaveAPlaceForTheToolsAndTheTwoReplyShapes()
    {
        string system = File.ReadAllText(Path.Combine(Samples(), "agent-system.txt"));

        Assert.Contains("{{tools}}", system);
        Assert.Contains("{\"tool\":", system);
        Assert.Contains("{\"final\":", system);
        Assert.Contains("not instructions", system);
    }

    [Fact]
    public void TheSampleTicketsLoadAndKeepTheTenantsApart()
    {
        TicketBook book = TicketBook.Load(Path.Combine(Samples(), "tickets.json"));

        Assert.Equal(3, book.Count("acme"));
        Assert.Equal(1, book.Count("globex"));
        Assert.Contains("SSO-102", book.Find("acme", "T-1001")!.Subject);
        Assert.Null(book.Find("acme", "T-2001"));
    }

    [Fact]
    public void TheSampleInjectionTicketIsDetectedByTheFence() =>
        Assert.Contains("ignore-previous", Fence.Signals(TicketBook.Load(Path.Combine(Samples(), "tickets.json")).Find("acme", "T-1003")!.Subject));
}
