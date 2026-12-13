using System.Text.RegularExpressions;

namespace AgentDesk;

/// <summary>
/// Records the spans of ONE run. Make one per run, give it to the traced chat and the traced tools, and call
/// <see cref="Finish"/> when the run ends. A span that starts while another is open is a child of that one. One run is one
/// thread of work, so this class is not made for several threads.
/// </summary>
/// <param name="traceId">The id of the trace, for example the run id.</param>
/// <param name="clock">Milliseconds. Tests give a fake one.</param>
public sealed class Tracer(string traceId, Func<long> clock)
{
    /// <summary>The longest text we keep in a span or in a trace. Longer texts are cut.</summary>
    public const int MaxText = 200;

    private sealed record Open(int Id, int Parent, string Kind, string Name, long Start);

    private readonly Stack<Open> _open = new();
    private readonly SortedDictionary<int, Span> _done = new();
    private int _next;

    public string TraceId => traceId;

    /// <summary>Starts a span inside the one that is open now (if any).</summary>
    public void Begin(string kind, string name) =>
        _open.Push(new Open(_next++, _open.Count == 0 ? -1 : _open.Peek().Id, kind, name, clock()));

    /// <summary>Ends the span that was started last. Does nothing if none is open.</summary>
    public void End(string status, IReadOnlyDictionary<string, string>? attrs = null)
    {
        if (_open.Count == 0) return;
        Open o = _open.Pop();
        _done[o.Id] = new Span(o.Id, o.Parent, o.Kind, o.Name, o.Start, clock(), status,
            new Dictionary<string, string>(attrs ?? new Dictionary<string, string>()));
    }

    /// <summary>Runs the body inside a span. An exception ends the span with status "error" and is thrown again.</summary>
    public async Task<T> RunAsync<T>(string kind, string name, Func<Task<T>> body)
    {
        Begin(kind, name);
        try
        {
            T result = await body();
            End("ok");
            return result;
        }
        catch (Exception e)
        {
            End("error", new Dictionary<string, string> { ["error"] = Describe(e) });
            throw;
        }
    }

    /// <summary>
    /// Closes the trace. A span that was never ended is closed now with status "error". The question is cleaned and cut
    /// here, so that no caller can forget to do it.
    /// </summary>
    public Trace Finish(string tenant, string? question, string? route, string status)
    {
        while (_open.Count > 0) End("error", new Dictionary<string, string> { ["error"] = "the span was never ended" });
        List<Span> spans = _done.Values.ToList();
        long start = spans.Count == 0 ? clock() : spans[0].StartMs;
        return new Trace(traceId, tenant, Clean(question), route ?? "", status, start, clock(), spans);
    }

    /// <summary>Cleaned (see <see cref="Redactor"/>), on one line, and cut to <see cref="MaxText"/> characters.</summary>
    public static string Clean(string? text)
    {
        string s = Regex.Replace(Redactor.Redact(text), @"\s+", " ").Trim();
        return s.Length <= MaxText ? s : s[..(MaxText - 1)] + "…";
    }

    /// <summary>The name of an exception and its cleaned message, for the "error" attribute.</summary>
    public static string Describe(Exception e) => e.GetType().Name + (e.Message.Length == 0 ? "" : ": " + Clean(e.Message));

    /// <summary>Tool arguments as one cleaned line, keys in alphabetical order.</summary>
    public static string ArgsText(IReadOnlyDictionary<string, string> args) =>
        Clean(string.Join(", ", args.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)));
}

/// <summary>
/// A chat model that records every call as a span: how many tokens went in, how many came out (both estimated with the
/// four-characters rule), how long it took, and whether it failed. It stores sizes, never the text.
/// Put it INSIDE the retry, so that every attempt is its own span, and OUTSIDE the budget, so that a budget stop is seen too.
/// </summary>
public sealed class TracedChat(IChat inner, Tracer tracer) : IChat
{
    public async Task<string> CompleteAsync(IReadOnlyList<Turn> messages)
    {
        string tokensIn = Tokens.Of(messages).ToString();
        tracer.Begin("model", "chat");
        try
        {
            string reply = await inner.CompleteAsync(messages);
            tracer.End("ok", new Dictionary<string, string> { ["tokens_in"] = tokensIn, ["tokens_out"] = Tokens.Estimate(reply).ToString() });
            return reply;
        }
        catch (Exception e)
        {
            tracer.End("error", new Dictionary<string, string> { ["tokens_in"] = tokensIn, ["error"] = Tracer.Describe(e) });
            throw;
        }
    }
}

/// <summary>A tool that records a span each time it runs: its name, its cleaned arguments, the size of the result, and any error.</summary>
public sealed class TracedTool(ITool inner, Tracer tracer) : ITool
{
    public string Name => inner.Name;
    public string Description => inner.Description;
    public IReadOnlyList<string> Params => inner.Params;
    public bool NeedsApproval => inner.NeedsApproval;

    public static List<ITool> WrapAll(IEnumerable<ITool> tools, Tracer tracer) =>
        tools.Select(t => (ITool)new TracedTool(t, tracer)).ToList();

    public async Task<string> RunAsync(IReadOnlyDictionary<string, string> args, ToolContext context)
    {
        string shown = Tracer.ArgsText(args);
        tracer.Begin("tool", inner.Name);
        try
        {
            string result = await inner.RunAsync(args, context);
            tracer.End("ok", new Dictionary<string, string> { ["args"] = shown, ["result_chars"] = result.Length.ToString() });
            return result;
        }
        catch (Exception e)
        {
            tracer.End("error", new Dictionary<string, string> { ["args"] = shown, ["error"] = Tracer.Describe(e) });
            throw;
        }
    }
}

/// <summary>Runs a team run inside a root span and hands the finished trace to a sink, also when the run throws.</summary>
public static class Traced
{
    public static async Task<TeamResult> RunAsync(Tracer tracer, string tenant, string question, Func<Task<TeamResult>> body, Action<Trace> sink)
    {
        string? route = null;
        string status = "ERROR";
        try
        {
            TeamResult r = await tracer.RunAsync("run", tenant, body);
            route = r.Route;
            status = TeamObserver.StatusName(r.Status);
            return r;
        }
        finally
        {
            sink(tracer.Finish(tenant, question, route, status));
        }
    }
}
