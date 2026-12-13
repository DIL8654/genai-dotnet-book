using System.Diagnostics;
using System.Text;
using System.Threading.Channels;

namespace AgentDesk;

/// <summary>
/// How lines get to and from an MCP server. Over stdio it is the standard input and output of a child process.
/// Tests use a loopback that calls a server in the same process.
/// </summary>
public interface IMcpTransport : IDisposable
{
    /// <summary>Sends one message (one line, no new line inside).</summary>
    Task SendAsync(string line);

    /// <summary>Waits at most this long for the next line. Returns null on timeout. Throws <see cref="McpException"/> if the server is gone.</summary>
    Task<string?> ReceiveAsync(int timeoutMs);
}

/// <summary>A transport that calls a server in the same process. No child process: the answer is ready when send returns. For tests and demos.</summary>
public sealed class LoopbackTransport(McpServer server) : IMcpTransport
{
    private readonly Queue<string> _answers = new();

    public async Task SendAsync(string line)
    {
        string? answer = await server.HandleAsync(line);
        if (answer is not null) _answers.Enqueue(answer);
    }

    public Task<string?> ReceiveAsync(int timeoutMs) =>
        Task.FromResult<string?>(_answers.Count > 0 ? _answers.Dequeue() : null);

    public void Dispose()
    {
    }
}

/// <summary>
/// The stdio transport of MCP: the client starts the server as a child process, writes one JSON message per line to its
/// standard input and reads one per line from its standard output. The server's standard error goes to ours, for logs.
/// A reader task puts the lines in a channel, so that <see cref="ReceiveAsync"/> can give up after a timeout.
/// </summary>
public sealed class StdioTransport : IMcpTransport
{
    private const string End = "\u0000end";

    private readonly Process _process;
    private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();

    public StdioTransport(IReadOnlyList<string> command)
    {
        var info = new ProcessStartInfo(command[0])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
        };
        foreach (string arg in command.Skip(1)) info.ArgumentList.Add(arg);
        try
        {
            _process = Process.Start(info) ?? throw new McpException("could not start the MCP server (" + string.Join(" ", command) + ")");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new McpException($"could not start the MCP server ({string.Join(" ", command)}): {e.Message}");
        }
        _ = Task.Run(async () =>
        {
            try
            {
                string? line;
                while ((line = await _process.StandardOutput.ReadLineAsync()) is not null) _lines.Writer.TryWrite(line);
            }
            catch (IOException)
            {
                // the process ended
            }
            finally
            {
                _lines.Writer.TryWrite(End);
            }
        });
    }

    public async Task SendAsync(string line)
    {
        if (line.Contains('\n') || line.Contains('\r')) throw new McpException("a message must not contain a new line");
        try
        {
            await _process.StandardInput.WriteAsync(line + "\n");
            await _process.StandardInput.FlushAsync();
        }
        catch (IOException e)
        {
            throw new McpException("the MCP server process is not reading: " + e.Message);
        }
    }

    public async Task<string?> ReceiveAsync(int timeoutMs)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            string line = await _lines.Reader.ReadAsync(cts.Token);
            if (line == End)
            {
                _lines.Writer.TryWrite(End);
                throw new McpException("the MCP server process ended");
            }
            return line;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        try
        {
            _process.StandardInput.Close();
            if (!_process.WaitForExit(2000)) _process.Kill();
        }
        catch (Exception)
        {
            // already gone
        }
        _process.Dispose();
    }
}
