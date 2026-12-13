using System.Text;

namespace AgentDesk;

/// <summary>
/// The ticket tools as a stand-alone MCP server, one process for one customer: <c>dotnet run -- mcp-serve SAMPLES_DIR TENANT</c>.
/// Standard output carries ONLY protocol messages. Anything else printed there would break the client, so logs go to
/// standard error, and this must run before the program writes anything else.
/// </summary>
public static class TicketServer
{
    public static async Task<int> RunAsync(string samplesDir, string tenant)
    {
        TicketBook book = TicketBook.Load(Path.Combine(samplesDir, "tickets.json"));
        var server = new McpServer("fjordline-tickets", new ToolBox([Tools.LookupTicket(book), Tools.CreateTicket(book)]), new ToolContext(tenant, "mcp"));
        Console.Error.WriteLine("fjordline-tickets MCP server ready for tenant " + tenant);
        var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        await server.ServeAsync(input, output);
        return 0;
    }
}
