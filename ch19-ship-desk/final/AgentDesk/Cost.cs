using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// The settings of chapter 18, from environment variables. Cache: keep answers and give them again for the same question
/// (default false). TtlSeconds: how long an answer may be given again. MaxEntries: the most answers kept; the one used longest
/// ago goes first. LargeModel: the bigger model to use when the small one fails or cuts off; empty means no cascade.
/// </summary>
public sealed record CostSettings(bool Cache, long TtlSeconds, int MaxEntries, string LargeModel)
{
    public bool Cascade => LargeModel.Length > 0;

    public static CostSettings From(Func<string, string?> get)
    {
        string mode = Text(get, "COST_CACHE", "off").ToLowerInvariant();
        if (mode is not ("on" or "off")) throw new ArgumentException($"COST_CACHE must be on or off, not \"{mode}\"");
        return new CostSettings(mode == "on", Whole(get, "COST_CACHE_TTL_SECONDS", 3600), (int)Whole(get, "COST_CACHE_MAX_ENTRIES", 200), Text(get, "COST_LARGE_MODEL", ""));
    }

    public static CostSettings Defaults() => From(_ => null);

    private static string Text(Func<string, string?> get, string key, string fallback) =>
        string.IsNullOrWhiteSpace(get(key)) ? fallback : get(key)!.Trim();

    private static long Whole(Func<string, string?> get, string key, long fallback)
    {
        string? v = get(key);
        if (string.IsNullOrWhiteSpace(v)) return fallback;
        if (!long.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long n)) throw new ArgumentException($"{key} must be a whole number, not \"{v}\"");
        if (n < 1) throw new ArgumentException($"{key} must be 1 or more, not {n}");
        return n;
    }
}

/// <summary>
/// Answers kept for a while. The one used longest ago goes first when the cache is full, and an answer older than the time
/// to live is never given. With a file, the cache lives from one run of the program to the next: the file holds one JSON line
/// for each answer, so IT HOLDS ANSWERS IN CLEAR TEXT. Treat it like the data it holds (private, short-lived, never committed).
/// A write that fails only prints a warning: the cache is an extra, and must never break a run.
/// </summary>
public sealed class ChatCache
{
    /// <summary>The name of the file in the runs folder.</summary>
    public const string File = "chat-cache.jsonl";

    private sealed record Entry(long StoredAt, string Value);

    private readonly int _maxEntries;
    private readonly long _ttlMillis;
    private readonly Func<long> _clock;
    private readonly string? _file;
    private readonly Dictionary<string, LinkedListNode<KeyValuePair<string, Entry>>> _index = [];
    private readonly LinkedList<KeyValuePair<string, Entry>> _order = new();
    private readonly object _lock = new();

    /// <param name="file">where answers are kept between runs, or null for memory only</param>
    public ChatCache(int maxEntries, long ttlMillis, Func<long> clock, string? file)
    {
        _maxEntries = maxEntries;
        _ttlMillis = ttlMillis;
        _clock = clock;
        _file = file;
        Load();
    }

    public string? Get(string key)
    {
        lock (_lock)
        {
            if (!_index.TryGetValue(key, out var node)) return null;
            if (_clock() - node.Value.Value.StoredAt >= _ttlMillis)
            {
                Remove(key);
                return null;
            }
            _order.Remove(node);
            _order.AddLast(node);
            return node.Value.Value.Value;
        }
    }

    public void Put(string key, string value)
    {
        lock (_lock)
        {
            long now = _clock();
            Store(key, new Entry(now, value));
            if (_file is null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file))!);
                System.IO.File.AppendAllText(_file, JsonSerializer.Serialize(new { k = key, t = now, v = value }) + "\n");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"warning: the answer cache could not be written ({e.Message})");
            }
        }
    }

    public int Size
    {
        get
        {
            lock (_lock) return _index.Count;
        }
    }

    private void Store(string key, Entry entry)
    {
        Remove(key);
        _index[key] = _order.AddLast(new KeyValuePair<string, Entry>(key, entry));
        while (_index.Count > _maxEntries) Remove(_order.First!.Value.Key);
    }

    private void Remove(string key)
    {
        if (!_index.Remove(key, out var node)) return;
        _order.Remove(node);
    }

    private void Load()
    {
        if (_file is null || !System.IO.File.Exists(_file)) return;
        try
        {
            foreach (string line in System.IO.File.ReadAllLines(_file))
            {
                try
                {
                    using JsonDocument doc = JsonDocument.Parse(line);
                    JsonElement m = doc.RootElement;
                    string k = m.GetProperty("k").GetString()!;
                    string v = m.GetProperty("v").GetString()!;
                    long t = m.GetProperty("t").GetInt64();
                    if (_clock() - t < _ttlMillis) Store(k, new Entry(t, v));
                }
                catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
                {
                    // a broken line is skipped: the cache only ever makes things faster
                }
            }
        }
        catch (IOException e)
        {
            Console.Error.WriteLine($"warning: the answer cache could not be read ({e.Message})");
        }
    }
}

/// <summary>
/// A chat model that gives an answer again when the same customer sends the same messages. A hit costs no model call and
/// no budget. Every lookup is a "cache" span ("hit" or "miss") in the trace, with the tokens a hit saved.
/// Put it OUTSIDE the retry, the trace and the budget, and INSIDE the guard, so that a kept answer is checked again every time.
/// </summary>
public sealed class CachedChat(IChat inner, ChatCache cache, string tenant, Tracer tracer) : IChat
{
    public async Task<string> CompleteAsync(IReadOnlyList<Turn> messages)
    {
        string key = CacheKey.Of(tenant, messages);
        string? kept = cache.Get(key);
        tracer.Begin("cache", kept is not null ? "hit" : "miss");
        if (kept is not null)
        {
            tracer.End("ok", new Dictionary<string, string>
            {
                ["tokens_in_saved"] = messages.Sum(m => Tokens.Of(m)).ToString(CultureInfo.InvariantCulture),
                ["tokens_out_saved"] = Tokens.Estimate(kept).ToString(CultureInfo.InvariantCulture),
            });
            return kept;
        }
        tracer.End("ok");
        string reply = await inner.CompleteAsync(messages);
        if (!string.IsNullOrWhiteSpace(reply)) cache.Put(key, reply);
        return reply;
    }
}

/// <summary>
/// Is the small model's reply good enough to keep? Cheap checks only: a reply that is empty, or that is JSON cut off in
/// the middle (a bracket or a quote that is never closed), is not. It does NOT judge if the answer is right: only a person, a
/// test or the evaluation of chapter 15 can do that.
/// </summary>
public static class Escalation
{
    /// <returns>null if the reply is fine, otherwise "blank" or "cut-off"</returns>
    public static string? Reason(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply)) return "blank";
        string t = reply.Trim();
        if (t[0] is not ('{' or '[')) return null;
        int depth = 0;
        bool inString = false, escaped = false;
        foreach (char c in t)
        {
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
            }
            else if (c == '"') inString = true;
            else if (c is '{' or '[') depth++;
            else if (c is '}' or ']') depth--;
        }
        return depth != 0 || inString ? "cut-off" : null;
    }
}

/// <summary>
/// Tries the small, cheap model first. If it fails (after its own retries), or its reply is blank or cut off, the same
/// messages go to the large model. Each decision is a "cascade" span ("kept" or "escalated", with the reason).
/// Both models should share ONE budget, so that the cascade cannot double what a run may spend.
/// </summary>
public sealed class CascadeChat(IChat small, IChat large, Tracer tracer) : IChat
{
    public async Task<string> CompleteAsync(IReadOnlyList<Turn> messages)
    {
        string? reply = null;
        string? reason;
        try
        {
            reply = await small.CompleteAsync(messages);
            reason = Escalation.Reason(reply);
        }
        catch (ModelCallException)
        {
            reason = "error";
        }
        tracer.Begin("cascade", reason is null ? "kept" : "escalated");
        tracer.End("ok", reason is null ? null : new Dictionary<string, string> { ["reason"] = reason });
        return reason is null ? reply! : await large.CompleteAsync(messages);
    }
}

/// <summary>
/// Where the money and the time go, from the traces. Two tables: for each tenant, what the cache and the cascade did,
/// and for each kind of work (model call, tool), how many, how long, and how the time is spread (p50 and p95).
/// Tokens are estimates, so cost is too. Saved tokens are the tokens of the calls that the cache answered.
/// </summary>
public static class CostReport
{
    private sealed class Row
    {
        public int Calls, Hits, Misses, Kept, Escalated;
        public long SavedIn, SavedOut;
    }

    public static string Render(IReadOnlyList<Trace> traces, Usage.Rates rates)
    {
        var byTenant = new SortedDictionary<string, Row>(StringComparer.Ordinal);
        var times = new SortedDictionary<string, List<long>>(StringComparer.Ordinal);
        bool any = false;
        foreach (Trace t in traces)
        {
            if (!byTenant.TryGetValue(t.Tenant, out Row? row)) byTenant[t.Tenant] = row = new Row();
            row.Calls += t.Spans.Count(s => s.Kind == "model");
            foreach (Span s in t.Spans)
            {
                switch (s.Kind)
                {
                    case "cache":
                        any = true;
                        if (s.Name == "hit")
                        {
                            row.Hits++;
                            row.SavedIn += s.Num("tokens_in_saved");
                            row.SavedOut += s.Num("tokens_out_saved");
                        }
                        else row.Misses++;
                        break;
                    case "cascade":
                        any = true;
                        if (s.Name == "kept") row.Kept++;
                        else row.Escalated++;
                        break;
                    case "model" or "tool":
                        string key = s.Kind + " " + (s.Kind == "model" ? "chat" : s.Name);
                        if (!times.TryGetValue(key, out List<long>? list)) times[key] = list = [];
                        list.Add(s.Millis);
                        break;
                }
            }
        }
        var sb = new StringBuilder();
        if (!any)
        {
            sb.Append($"No cache or cascade spans in {traces.Count} run(s). Turn the cache on (COST_CACHE=on) and run the team.\n\n");
        }
        else
        {
            sb.Append(string.Format(CultureInfo.InvariantCulture, "{0,-10} {1,6} {2,5} {3,6} {4,8} {5,7} {6,9} {7,10} {8,6} {9,9}\n",
                "tenant", "calls", "hits", "misses", "hit rate", "kept", "escalated", "tokens saved", "", "cost saved"));
            var total = new Row();
            foreach (var (tenant, r) in byTenant)
            {
                sb.Append(Line(tenant, r, rates));
                total.Calls += r.Calls; total.Hits += r.Hits; total.Misses += r.Misses; total.Kept += r.Kept; total.Escalated += r.Escalated;
                total.SavedIn += r.SavedIn; total.SavedOut += r.SavedOut;
            }
            sb.Append(Line("TOTAL", total, rates)).Append('\n');
        }
        sb.Append(string.Format(CultureInfo.InvariantCulture, "{0,-22} {1,6} {2,9} {3,7} {4,8} {5,8}\n", "where the time goes", "count", "total ms", "share", "p50 ms", "p95 ms"));
        long sum = times.Values.SelectMany(v => v).Sum();
        foreach (var (key, values) in times.OrderByDescending(e => e.Value.Sum()))
        {
            long all = values.Sum();
            sb.Append(string.Format(CultureInfo.InvariantCulture, "{0,-22} {1,6} {2,9} {3,6}% {4,8} {5,8}\n", key, values.Count, all,
                sum == 0 ? 0 : (long)Math.Round(100.0 * all / sum, MidpointRounding.AwayFromZero), Health.Percentile(values, 50), Health.Percentile(values, 95)));
        }
        if (times.Count == 0) sb.Append("(no model or tool spans)\n");
        return sb.ToString();
    }

    private static string Line(string name, Row r, Usage.Rates rates)
    {
        int lookups = r.Hits + r.Misses;
        string rate = lookups == 0 ? "-" : (long)Math.Round(100.0 * r.Hits / lookups, MidpointRounding.AwayFromZero) + "%";
        return string.Format(CultureInfo.InvariantCulture, "{0,-10} {1,6} {2,5} {3,6} {4,8} {5,7} {6,9} {7,10} {8,6} {9,9:F4}\n", name, r.Calls, r.Hits, r.Misses, rate,
            r.Kept, r.Escalated, r.SavedIn + r.SavedOut, "", rates.Cost(r.SavedIn, r.SavedOut));
    }
}
