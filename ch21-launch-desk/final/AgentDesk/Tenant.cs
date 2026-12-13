using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace AgentDesk;

/// <summary>
/// The settings of chapter 20: how much may one tenant use? RatePerMinute: average requests a minute that one tenant may start
/// (default 30). Burst: how many it may start at once, after being quiet (default 5). DailyTokens: tokens a tenant may use in
/// one day, 0 for no limit (default 0). Overrides: a different daily limit for some tenants, like acme=200000,globex=50000.
/// Zone: the time zone that says where a day starts and ends (default UTC).
/// Environment variables: TENANT_RATE_PER_MINUTE, TENANT_BURST, TENANT_DAILY_TOKENS, TENANT_DAILY_TOKENS_OVERRIDES, TENANT_ZONE.
/// </summary>
public sealed record TenantLimits(int RatePerMinute, int Burst, long DailyTokens, IReadOnlyDictionary<string, long> Overrides, TimeZoneInfo Zone)
{
    public static TenantLimits From(Func<string, string?> get) => new(
        (int)Whole(get, "TENANT_RATE_PER_MINUTE", 30, 1),
        (int)Whole(get, "TENANT_BURST", 5, 1),
        Whole(get, "TENANT_DAILY_TOKENS", 0, 0),
        ParseOverrides(get("TENANT_DAILY_TOKENS_OVERRIDES")),
        ParseZone(get("TENANT_ZONE")));

    public static TenantLimits Defaults() => From(_ => null);

    /// <summary>The daily limit of one tenant: its own, or the general one. 0 means no limit.</summary>
    public long DailyLimit(string tenant) => Overrides.TryGetValue(tenant, out long n) ? n : DailyTokens;

    private static long Whole(Func<string, string?> get, string key, long fallback, long lowest)
    {
        string? v = get(key);
        if (string.IsNullOrWhiteSpace(v)) return fallback;
        if (!long.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long n)) throw new ArgumentException($"{key} must be a whole number, not \"{v}\"");
        if (n < lowest) throw new ArgumentException($"{key} must be {lowest} or more, not {n}");
        return n;
    }

    private static Dictionary<string, long> ParseOverrides(string? text)
    {
        var map = new Dictionary<string, long>();
        if (string.IsNullOrWhiteSpace(text)) return map;
        foreach (string part in text.Split(','))
        {
            string[] kv = part.Trim().Split('=');
            if (kv.Length != 2 || kv[0].Trim().Length == 0)
                throw new ArgumentException($"TENANT_DAILY_TOKENS_OVERRIDES must look like acme=200000,globex=50000, not \"{text}\"");
            if (!long.TryParse(kv[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) || n < 0)
                throw new ArgumentException($"TENANT_DAILY_TOKENS_OVERRIDES: \"{kv[1].Trim()}\" is not a whole number of tokens");
            map[kv[0].Trim()] = n;
        }
        return map;
    }

    private static TimeZoneInfo ParseZone(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return TimeZoneInfo.Utc;
        try { return TimeZoneInfo.FindSystemTimeZoneById(text.Trim()); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new ArgumentException($"TENANT_ZONE must be a time zone like Europe/Oslo or UTC, not \"{text.Trim()}\"");
        }
    }

    /// <summary>The start of a day in this zone, in milliseconds since 1970 (UTC).</summary>
    public long DayStart(DateOnly day) =>
        new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), Zone), TimeSpan.Zero).ToUnixTimeMilliseconds();

    public DateOnly DayOf(long millis) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(millis), Zone).DateTime);
}

/// <summary>
/// THE LAB OF CHAPTER 20. A token bucket: the usual way to let a customer send bursts and still keep an average rate.
/// The bucket holds up to <c>capacity</c> tokens and gets <c>refillPerSecond</c> new tokens each second. Each request takes
/// one token. With no token, the request must wait. The clock is given by the caller (in milliseconds), so a test can control time.
///
/// Write <see cref="Refill"/> and <see cref="TryTake"/>. The rules:
///   1. The bucket starts FULL, at the time of the first call: the first call to Refill sets _tokens to the capacity and
///      remembers that time in _last.
///   2. Later, Refill(now) adds (now - _last) * refillPerSecond / 1000 tokens, never above the capacity, and moves _last to now.
///   3. If the clock goes back (now &lt; _last) nothing is added and _last does not move.
///   4. TryTake(now) first refills. If at least 1 token is there, it takes one and returns true. Otherwise it takes nothing and returns false.
/// </summary>
public sealed class TokenBucket
{
    private readonly int _capacity;
    private readonly double _refillPerSecond;
    private double _tokens;
    private long _last;
    private bool _started;
    private readonly object _lock = new();

    public TokenBucket(int capacity, double refillPerSecond)
    {
        if (capacity < 1) throw new ArgumentException($"the capacity must be 1 or more, not {capacity}");
        if (!(refillPerSecond > 0)) throw new ArgumentException($"the refill rate must be more than 0, not {refillPerSecond.ToString(CultureInfo.InvariantCulture)}");
        _capacity = capacity;
        _refillPerSecond = refillPerSecond;
    }

    internal void Refill(long nowMillis)
    {
        if (!_started)
        {
            _started = true;
            _tokens = _capacity;
            _last = nowMillis;
            return;
        }
        if (nowMillis < _last) return;
        _tokens = Math.Min(_capacity, _tokens + (nowMillis - _last) * _refillPerSecond / 1000.0);
        _last = nowMillis;
    }

    public bool TryTake(long nowMillis)
    {
        lock (_lock)
        {
            Refill(nowMillis);
            if (_tokens < 1.0) return false;
            _tokens -= 1.0;
            return true;
        }
    }

    /// <summary>How long until one token is there again: 0 if there is one now. Uses <see cref="Refill"/>.</summary>
    public long RetryAfterMillis(long nowMillis)
    {
        lock (_lock)
        {
            Refill(nowMillis);
            if (_tokens >= 1.0) return 0;
            return (long)Math.Ceiling((1.0 - _tokens) / _refillPerSecond * 1000.0);
        }
    }
}

/// <summary>
/// Asks, before a run starts: may this tenant run now? Two limits, checked in this order. First the daily token budget, from the
/// traces on disk, so it holds across runs and across programs (this check takes no token from the bucket). Then the rate, with one
/// <see cref="TokenBucket"/> for each tenant, kept in memory (a bucket lives only as long as the program does).
/// One tenant's use never changes the verdict of another tenant.
/// </summary>
public sealed class TenantGate(TenantLimits limits)
{
    /// <param name="Kind">"ok", "budget" or "rate"</param>
    public sealed record Verdict(bool Allowed, string Kind, string Message);

    private readonly ConcurrentDictionary<string, TokenBucket> _buckets = new();

    public Verdict Check(string tenant, IReadOnlyList<Trace> traces, long nowMillis)
    {
        long limit = limits.DailyLimit(tenant);
        if (limit > 0)
        {
            long used = TokensOn(traces, tenant, limits.DayOf(nowMillis), limits);
            if (used >= limit)
                return new Verdict(false, "budget", $"tenant {tenant} has used {used} of its {limit} tokens today. Try again tomorrow, or ask for a bigger budget.");
        }
        TokenBucket bucket = _buckets.GetOrAdd(tenant, _ => new TokenBucket(limits.Burst, limits.RatePerMinute / 60.0));
        if (!bucket.TryTake(nowMillis))
        {
            long seconds = Math.Max(1, (bucket.RetryAfterMillis(nowMillis) + 999) / 1000);
            return new Verdict(false, "rate", $"tenant {tenant} is sending too fast. Try again in {seconds} s.");
        }
        return new Verdict(true, "ok", "");
    }

    /// <summary>Input and output tokens of the model calls of one tenant, in one day of the zone of the limits.</summary>
    public static long TokensOn(IReadOnlyList<Trace> traces, string tenant, DateOnly day, TenantLimits limits)
    {
        long from = limits.DayStart(day);
        long to = limits.DayStart(day.AddDays(1));
        long sum = 0;
        foreach (Trace t in traces)
        {
            if (t.Tenant != tenant || t.StartMs < from || t.StartMs >= to) continue;
            foreach (Span s in t.Spans)
                if (s.Kind == "model") sum += s.Num("tokens_in") + s.Num("tokens_out");
        }
        return sum;
    }
}

/// <summary>
/// The command <c>tenant-bill [YYYY-MM-DD]</c>: for one day, who used what. One line for each tenant: runs, runs that the limits
/// stopped, tokens, the share of all tokens, the daily limit and the estimated cost.
/// </summary>
public static class TenantBill
{
    public static string Render(IReadOnlyList<Trace> traces, DateOnly day, TenantLimits limits, Usage.Rates rates)
    {
        long from = limits.DayStart(day), to = limits.DayStart(day.AddDays(1));
        var tenants = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Trace t in traces) if (t.StartMs >= from && t.StartMs < to) tenants.Add(t.Tenant);
        foreach (string t in limits.Overrides.Keys) tenants.Add(t);
        var sb = new StringBuilder();
        sb.Append(string.Format(CultureInfo.InvariantCulture, "{0,-10} {1,5} {2,8} {3,9} {4,6} {5,10} {6,9}\n", "tenant", "runs", "limited", "tokens", "share", "limit", "cost"));
        long all = tenants.Sum(t => TenantGate.TokensOn(traces, t, day, limits));
        long runsTotal = 0, limitedTotal = 0;
        double costTotal = 0;
        foreach (string tenant in tenants)
        {
            int runs = 0, limited = 0;
            long tin = 0, tout = 0;
            foreach (Trace t in traces)
            {
                if (t.Tenant != tenant || t.StartMs < from || t.StartMs >= to) continue;
                if (t.Status == "LIMITED") { limited++; continue; }
                runs++;
                foreach (Span s in t.Spans.Where(s => s.Kind == "model")) { tin += s.Num("tokens_in"); tout += s.Num("tokens_out"); }
            }
            double cost = rates.Cost(tin, tout);
            long limit = limits.DailyLimit(tenant);
            string share = all == 0 ? "-" : (long)Math.Round(100.0 * (tin + tout) / all, MidpointRounding.AwayFromZero) + "%";
            sb.Append(string.Format(CultureInfo.InvariantCulture, "{0,-10} {1,5} {2,8} {3,9} {4,6} {5,10} {6,9:F4}\n", tenant, runs, limited, tin + tout, share, limit == 0 ? "-" : limit.ToString(CultureInfo.InvariantCulture), cost));
            runsTotal += runs; limitedTotal += limited; costTotal += cost;
        }
        sb.Append(string.Format(CultureInfo.InvariantCulture, "{0,-10} {1,5} {2,8} {3,9} {4,6} {5,10} {6,9:F4}\n", "TOTAL", runsTotal, limitedTotal, all, all == 0 ? "-" : "100%", "", costTotal));
        return sb.ToString();
    }
}
