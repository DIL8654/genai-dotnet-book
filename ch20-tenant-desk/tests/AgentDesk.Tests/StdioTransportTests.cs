namespace AgentDesk.Tests;

/// <summary>These tests start real child processes. They need no network and no database.</summary>
public class StdioTransportTests
{
    [Fact]
    public async Task AProcessThatEndsInsteadOfAnsweringIsReported()
    {
        // "dotnet --version" prints one line that is not a message, then ends.
        using var c = new McpClient(new StdioTransport(["dotnet", "--version"]), 15_000);

        var e = await Assert.ThrowsAsync<McpException>(() => c.InitializeAsync());

        Assert.True(e.Message.Contains("not a message") || e.Message.Contains("process ended"), e.Message);
    }

    [Fact]
    public void ACommandThatCannotBeStartedIsReported()
    {
        var e = Assert.Throws<McpException>(() => new StdioTransport(["/no/such/program-xyz"]));

        Assert.Contains("could not start", e.Message);
    }
}
