using System.Globalization;

namespace AgentDesk;

/// <summary>The settings of chapter 16, read from environment variables. A missing variable takes its default.</summary>
public sealed record ObsSettings(Usage.Rates Rates, Health.Thresholds Thresholds, int Window, int SampleEvery)
{
    /// <param name="get">Gives the value of a variable by name, or null when it is not set.</param>
    public static ObsSettings From(Func<string, string?> get) => new(
        new Usage.Rates(Number(get, "OBS_PRICE_IN_PER_1K", 0.0), Number(get, "OBS_PRICE_OUT_PER_1K", 0.0)),
        new Health.Thresholds(Number(get, "OBS_MAX_BAD_RATE", 0.10), (long)Number(get, "OBS_MAX_P95_MS", 60000),
            Number(get, "OBS_MAX_AVG_MODEL_CALLS", 8), Number(get, "OBS_MAX_MODEL_FAIL_RATE", 0.05), (int)Number(get, "OBS_MIN_RUNS", 20)),
        (int)Number(get, "OBS_WINDOW", 50), (int)Number(get, "OBS_SAMPLE_EVERY", 10));

    public static ObsSettings Defaults() => From(_ => null);

    private static double Number(Func<string, string?> get, string key, double fallback)
    {
        string? v = get(key);
        if (string.IsNullOrWhiteSpace(v)) return fallback;
        if (!double.TryParse(v.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double n))
            throw new ArgumentException($"{key} must be a number, but it is \"{v}\"");
        return n;
    }
}

/// <summary>
/// The commands that only read files, so they need no model, no database and no tool server:
/// traces, trace-show, usage, health, sample, guard-report, redteam, cost-report, cache-clear and eval-compare. A wrong id or a missing file is one clear line, never a stack trace.
/// </summary>
public static class OfflineCommands
{
    /// <returns>true if the arguments were one of these commands (also when it ended with an error line), false if not.</returns>
    public static bool Run(string[] args, string runsDir, ObsSettings obs, TextWriter output) =>
        Run(args, runsDir, obs, GuardSettings.Defaults(), output);

    public static bool Run(string[] args, string runsDir, ObsSettings obs, GuardSettings guard, TextWriter output) =>
        Run(args, runsDir, obs, guard, TenantLimits.Defaults(), output);

    public static bool Run(string[] args, string runsDir, ObsSettings obs, GuardSettings guard, TenantLimits limits, TextWriter output)
    {
        if (args.Length == 0) return false;
        string traces = Path.Combine(runsDir, TraceStore.Traces);
        try
        {
            switch (args[0])
            {
                case "traces" when args.Length <= 2:
                {
                    int n = args.Length == 2 ? Count(args[1]) : 10;
                    List<Trace> all = TraceStore.ReadAll(traces);
                    if (all.Count == 0) Line(output, "There are no traces yet: run the team once first.");
                    foreach (Trace t in all.Skip(Math.Max(0, all.Count - n))) Line(output, TraceRender.Summary(t));
                    return true;
                }
                case "trace-show" when args.Length == 2:
                {
                    List<Trace> all = TraceStore.ReadAll(traces);
                    all.AddRange(TraceStore.ReadAll(Path.Combine(runsDir, TraceStore.EvalTraces)));
                    output.Write(TraceRender.Render(TraceStore.Find(all, args[1])));
                    return true;
                }
                case "usage" when args.Length == 1:
                {
                    List<Trace> all = TraceStore.ReadAll(traces);
                    if (all.Count == 0) Line(output, "There are no traces yet: run the team once first.");
                    else output.Write(Usage.Render(Usage.ByTenant(all, obs.Rates)));
                    return true;
                }
                case "health" when args.Length == 1:
                {
                    List<Trace> all = TraceStore.ReadAll(traces);
                    int w = Math.Max(1, obs.Window);
                    int cut = Math.Max(0, all.Count - w);
                    Health.Result now = Health.Check(all.Skip(cut).ToList(), obs.Thresholds);
                    Health.Result? before = cut == 0 ? null : Health.Check(all.Skip(Math.Max(0, cut - w)).Take(cut - Math.Max(0, cut - w)).ToList(), obs.Thresholds);
                    output.Write(Health.Render(now, before, obs.Thresholds));
                    return true;
                }
                case "sample" when args.Length <= 2:
                {
                    string target = args.Length == 2 ? args[1] : Path.Combine(runsDir, "sampled.jsonl");
                    List<Trace> picked = Sampler.Pick(TraceStore.ReadAll(traces), obs.SampleEvery);
                    var lines = new List<string>
                    {
                        "# Drafts from real runs. They are NOT tests yet.",
                        "# Read each one, add must_contain and must_not_contain, fix the route, then move it into your evaluation file.",
                    };
                    lines.AddRange(picked.Select(Sampler.Draft));
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
                    File.WriteAllText(target, string.Join("\n", lines) + "\n");
                    int bad = picked.Count(t => t.Bad);
                    Line(output, $"{picked.Count} draft(s) written to {target} ({bad} bad runs, {picked.Count - bad} others).");
                    return true;
                }
                case "redteam" when args.Length == 2:
                {
                    output.Write(RedTeam.Render(RedTeam.Run(RedTeam.Parse(File.ReadAllText(args[1])), guard)));
                    return true;
                }
                case "cost-report":
                {
                    output.Write(CostReport.Render(TraceStore.ReadAll(traces), obs.Rates));
                    return true;
                }
                case "tenant-bill":
                {
                    DateOnly day;
                    if (args.Length > 1)
                    {
                        if (!DateOnly.TryParseExact(args[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
                            throw new ArgumentException($"tenant-bill takes a day like 2026-12-11, not \"{args[1]}\"");
                    }
                    else day = limits.DayOf(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    output.Write(TenantBill.Render(TraceStore.ReadAll(traces), day, limits, obs.Rates));
                    return true;
                }
                case "cache-clear":
                {
                    string file = Path.Combine(runsDir, ChatCache.File);
                    bool had = System.IO.File.Exists(file);
                    if (had) System.IO.File.Delete(file);
                    Line(output, had ? "The answer cache is cleared." : "There was no answer cache.");
                    return true;
                }
                case "guard-report":
                {
                    output.Write(GuardReport.Render(TraceStore.ReadAll(traces)));
                    return true;
                }
                case "eval-compare" when args.Length == 3:
                {
                    var diff = EvalCompare.Compare(EvalReport.FromJson(File.ReadAllText(args[1])), EvalReport.FromJson(File.ReadAllText(args[2])));
                    output.Write(EvalCompare.Render(diff));
                    return true;
                }
                default:
                    return false;
            }
        }
        catch (Exception e) when (e is ArgumentException or IOException)
        {
            Line(output, "error: " + e.Message);
            return true;
        }
    }

    private static int Count(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : throw new ArgumentException($"traces needs a number, not \"{text}\"");

    /// <summary>Always a plain new line, so that the output is the same on every system.</summary>
    private static void Line(TextWriter output, string text) => output.Write(text + "\n");
}
