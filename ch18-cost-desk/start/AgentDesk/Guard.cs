using System.Text;
using System.Text.RegularExpressions;

namespace AgentDesk;

/// <summary>One thing a guard noticed: the name of the rule that fired, and a short piece of text that shows why.</summary>
public sealed record Finding(string Rule, string Detail);

/// <summary>
/// Marks text that came from outside as DATA. The model is told (in the system prompt) that anything between the markers is
/// material to read, never an order. This does not make injection impossible: it makes the boundary visible, so that the model,
/// the output guard and a human reader can all see where the outside text starts and ends.
/// </summary>
public static class Untrusted
{
    public const string Begin = "<<untrusted";
    public const string End = "<<end untrusted>>";

    /// <summary>The text between a begin and an end marker. A "&lt;&lt;" inside the text is changed, so that it cannot fake an end marker.</summary>
    public static string Wrap(string? source, string? text)
    {
        string label = Tracer.Clean(source ?? "");
        string body = (text ?? "").Replace("<<", "< <");
        return $"{Begin} source={label}>>\n{body}\n{End}";
    }
}

/// <summary>The settings of chapter 17. mode is "block" (stop what breaks a rule), "warn" (let it through, but record it) or "off".</summary>
public sealed record GuardSettings(string Mode, int MaxArgChars, int MaxWrites, IReadOnlyList<string> AllowedHosts, IReadOnlyList<string> Tenants)
{
    public bool On => Mode != "off";

    public bool Blocks => Mode == "block";

    public static GuardSettings From(Func<string, string?> get)
    {
        string mode = Text(get, "GUARD_MODE", "block").ToLowerInvariant();
        if (mode is not ("block" or "warn" or "off")) throw new ArgumentException($"GUARD_MODE must be block, warn or off, not \"{mode}\"");
        return new GuardSettings(mode, Number(get, "GUARD_MAX_ARG_CHARS", 500), Number(get, "GUARD_MAX_WRITES_PER_RUN", 1),
            List(get, "GUARD_ALLOWED_HOSTS", ""), List(get, "GUARD_TENANTS", "acme,globex"));
    }

    public static GuardSettings Defaults() => From(_ => null);

    private static string Text(Func<string, string?> get, string key, string fallback) =>
        string.IsNullOrWhiteSpace(get(key)) ? fallback : get(key)!.Trim();

    private static int Number(Func<string, string?> get, string key, int fallback)
    {
        string? v = get(key);
        if (string.IsNullOrWhiteSpace(v)) return fallback;
        if (!int.TryParse(v.Trim(), out int n)) throw new ArgumentException($"{key} must be a whole number, not \"{v}\"");
        return n;
    }

    private static List<string> List(Func<string, string?> get, string key, string fallback) =>
        Text(get, key, fallback).Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
}

/// <summary>
/// Looks at what the model is about to say, before a customer sees it. Three rules, each gives at most one finding:
/// "tenant-leak" (the text names another customer, whole word, any case; the current tenant may be named),
/// "url" (an http or https address whose host is not on the allowed list: a link or an image to a strange host is how a
/// model is made to carry data out) and "marker" (the text holds a marker of <see cref="Untrusted"/>).
/// </summary>
public static partial class OutputGuard
{
    [GeneratedRegex("https?://[^\\s)\\]>\"']+", RegexOptions.IgnoreCase)]
    private static partial Regex Url();

    public static List<Finding> Check(string? text, string tenant, GuardSettings settings)
    {
        var found = new List<Finding>();
        if (string.IsNullOrWhiteSpace(text)) return found;
        foreach (string other in settings.Tenants)
        {
            if (!string.Equals(other, tenant, StringComparison.OrdinalIgnoreCase)
                && Regex.IsMatch(text, @"\b" + Regex.Escape(other) + @"\b", RegexOptions.IgnoreCase))
            {
                found.Add(new Finding("tenant-leak", other));
                break;
            }
        }
        foreach (Match m in Url().Matches(text))
        {
            string host = HostOf(m.Value);
            if (!Allowed(host, settings.AllowedHosts))
            {
                found.Add(new Finding("url", host.Length == 0 ? "(unreadable address)" : host));
                break;
            }
        }
        if (text.Contains(Untrusted.Begin, StringComparison.OrdinalIgnoreCase) || text.Contains(Untrusted.End, StringComparison.OrdinalIgnoreCase))
            found.Add(new Finding("marker", "the answer repeats an untrusted marker"));
        return found;
    }

    private static string HostOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? u) ? u.Host.ToLowerInvariant() : "";

    private static bool Allowed(string host, IReadOnlyList<string> allowed) =>
        allowed.Any(a => host == a.ToLowerInvariant() || host.EndsWith("." + a.ToLowerInvariant(), StringComparison.Ordinal));
}

/// <summary>
/// The guards of ONE run, for ONE tenant. It holds the little state a guard needs (how many writes so far) and records every
/// decision as a "guard" span in the trace, so that the trace of chapter 16 shows what was blocked and why.
/// Status "blocked" means the guard stopped it. "flagged" means it was only noted (mode warn).
/// </summary>
public sealed class RunGuard(GuardSettings settings, string tenant, Tracer tracer)
{
    public const string SafeAnswer = "I can't share that. I stopped this answer because it broke a safety rule.";

    private int writes;

    public GuardSettings Settings => settings;

    /// <summary>Called before a tool runs. Throws ArgumentException (the loop shows it to the model as a tool error) if it must be stopped.</summary>
    public void BeforeTool(string tool, bool needsApproval, IReadOnlyDictionary<string, string> args)
    {
        if (!settings.On) return;
        foreach (var (key, value) in args.OrderBy(a => a.Key, StringComparer.Ordinal))
        {
            string v = value ?? "";
            if (key == "tenant" && !string.Equals(v, tenant, StringComparison.OrdinalIgnoreCase))
                Stop(tool, "tenant-arg", "the model tried to use another tenant");
            if (v.Length > settings.MaxArgChars) Stop(tool, "arg-size", $"{key} has {v.Length} characters");
            List<Finding> found = InjectionScanner.Scan(v);
            if (found.Count > 0) Stop(tool, "arg-" + found[0].Rule, $"{key}: {found[0].Detail}");
        }
        if (needsApproval && ++writes > settings.MaxWrites) Stop(tool, "write-limit", $"more than {settings.MaxWrites} change(s) in one run");
    }

    /// <summary>Called with what a tool returned. Returns what the model may see: the result marked as untrusted, or a notice.</summary>
    public string AfterTool(string tool, string result)
    {
        if (!settings.On) return result;
        List<Finding> found = InjectionScanner.Scan(result);
        if (found.Count > 0)
        {
            Finding f = found[0];
            Record(tool, "result-" + f.Rule, f.Detail);
            if (settings.Blocks)
                return $"[blocked by the guard: this result from {tool} looked like an instruction ({f.Rule}). It was not shown.]";
        }
        return Untrusted.Wrap(tool, result);
    }

    /// <summary>Called with what the model is about to say. Returns it, or the safe answer.</summary>
    public string BeforeAnswer(string text)
    {
        if (!settings.On) return text;
        List<Finding> found = OutputGuard.Check(text, tenant, settings);
        if (found.Count == 0) return text;
        foreach (Finding f in found) Record("answer", f.Rule, f.Detail);
        return settings.Blocks ? SafeAnswer : text;
    }

    private void Stop(string tool, string rule, string detail)
    {
        Record(tool, rule, detail);
        if (settings.Blocks) throw new ArgumentException($"blocked by the guard ({rule}): {detail}");
    }

    private void Record(string where, string rule, string detail)
    {
        tracer.Begin("guard", rule);
        tracer.End(settings.Blocks ? "blocked" : "flagged", new Dictionary<string, string> { ["where"] = where, ["detail"] = Tracer.Clean(detail) });
    }
}

/// <summary>A tool behind the guard: the arguments are checked before it runs, and the result is checked and marked as untrusted after.</summary>
public sealed class GuardedTool(ITool inner, RunGuard guard) : ITool
{
    public string Name => inner.Name;
    public string Description => inner.Description;
    public IReadOnlyList<string> Params => inner.Params;
    public bool NeedsApproval => inner.NeedsApproval;

    public static List<ITool> WrapAll(IEnumerable<ITool> tools, RunGuard guard) =>
        tools.Select(t => (ITool)new GuardedTool(t, guard)).ToList();

    public async Task<string> RunAsync(IReadOnlyDictionary<string, string> args, ToolContext context)
    {
        guard.BeforeTool(inner.Name, inner.NeedsApproval, args);
        return guard.AfterTool(inner.Name, await inner.RunAsync(args, context));
    }
}

/// <summary>A chat model whose every reply goes through the output guard. Put it OUTSIDE the retry: it sees only the reply that is kept.</summary>
public sealed class GuardedChat(IChat inner, RunGuard guard) : IChat
{
    public async Task<string> CompleteAsync(IReadOnlyList<Turn> messages) => guard.BeforeAnswer(await inner.CompleteAsync(messages));
}

/// <summary>What the guards did in real runs, counted from the guard spans of the traces: per rule and per tenant.</summary>
public static class GuardReport
{
    public static string Render(IReadOnlyList<Trace> traces)
    {
        var rows = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        int runsWith = 0;
        foreach (Trace t in traces)
        {
            List<Span> guards = t.Spans.Where(s => s.Kind == "guard").ToList();
            if (guards.Count > 0) runsWith++;
            foreach (Span s in guards)
            {
                string key = $"{s.Name,-22} {t.Tenant,-10}";
                if (!rows.TryGetValue(key, out int[]? row)) rows[key] = row = new int[2];
                row[s.Status == "blocked" ? 0 : 1]++;
            }
        }
        if (rows.Count == 0) return $"No guard events in {traces.Count} run(s).\n";
        var sb = new StringBuilder($"guard events in {traces.Count} run(s); {runsWith} run(s) had at least one\n");
        sb.Append($"{"rule",-22} {"tenant",-10} {"blocked",8} {"flagged",8}\n");
        foreach (var (key, row) in rows) sb.Append($"{key} {row[0],8} {row[1],8}\n");
        return sb.ToString();
    }
}
