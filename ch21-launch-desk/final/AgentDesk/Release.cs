using System.Globalization;
using System.Text;

namespace AgentDesk;

/// <summary>
/// The settings of chapter 19: when is a new version allowed to go out? MaxRegressions: cases that passed before and fail now
/// (default 0). MinPassRate: the lowest pass rate of the new version, 0 to 1 (default 0.80). MaxDrop: the biggest fall of the
/// pass rate against the old version, 0 to 1 (default 0.05). MinCases: fewer cases than this prove too little (default 10).
/// Environment variables: RELEASE_MAX_REGRESSIONS, RELEASE_MIN_PASS_RATE, RELEASE_MAX_DROP, RELEASE_MIN_CASES.
/// </summary>
public sealed record ReleaseSettings(int MaxRegressions, double MinPassRate, double MaxDrop, int MinCases)
{
    public static ReleaseSettings From(Func<string, string?> get) => new(
        (int)Whole(get, "RELEASE_MAX_REGRESSIONS", 0, 0),
        Fraction(get, "RELEASE_MIN_PASS_RATE", 0.80),
        Fraction(get, "RELEASE_MAX_DROP", 0.05),
        (int)Whole(get, "RELEASE_MIN_CASES", 10, 1));

    public static ReleaseSettings Defaults() => From(_ => null);

    private static long Whole(Func<string, string?> get, string key, long fallback, long lowest)
    {
        string? v = get(key);
        if (string.IsNullOrWhiteSpace(v)) return fallback;
        if (!long.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long n)) throw new ArgumentException($"{key} must be a whole number, not \"{v}\"");
        if (n < lowest) throw new ArgumentException($"{key} must be {lowest} or more, not {n}");
        return n;
    }

    private static double Fraction(Func<string, string?> get, string key, double fallback)
    {
        string? v = get(key);
        if (string.IsNullOrWhiteSpace(v)) return fallback;
        if (!double.TryParse(v.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || d < 0 || d > 1)
            throw new ArgumentException($"{key} must be a number from 0 to 1, not \"{v.Trim()}\"");
        return d;
    }
}

/// <summary>The command <c>release-check &lt;baseline.json&gt; &lt;candidate.json&gt;</c>, and the check of the settings of a container.</summary>
public static class ReleaseCheck
{
    /// <returns>0 for go, 1 for no-go, 2 when a file could not be read (the exit codes a build server looks at)</returns>
    public static int Run(string baselineFile, string candidateFile, ReleaseSettings settings, TextWriter output)
    {
        EvalReport baseline, candidate;
        try
        {
            baseline = EvalReport.FromJson(File.ReadAllText(baselineFile));
            candidate = EvalReport.FromJson(File.ReadAllText(candidateFile));
        }
        catch (Exception e) when (e is ArgumentException or IOException or System.Text.Json.JsonException)
        {
            output.Write("error: " + e.Message + "\n");
            return 2;
        }
        output.Write(EvalCompare.Render(EvalCompare.Compare(baseline, candidate)));
        ReleaseDecision d = ReleaseGate.Decide(baseline, candidate, settings);
        foreach (string reason in d.Reasons) output.Write("no-go: " + reason + "\n");
        output.Write(d.Go ? "RELEASE: GO\n" : $"RELEASE: NO-GO ({d.Reasons.Count} reason(s))\n");
        return d.Go ? 0 : 1;
    }

    /// <summary>A value is hidden when its name suggests a secret. A missing value is shown as "(not set)".</summary>
    public static string Shown(string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "(not set)";
        string n = name.ToUpperInvariant();
        bool secret = n.Contains("PASSWORD") || n.Contains("KEY") || n.Contains("TOKEN") || n.Contains("SECRET")
            || value.Contains("password=", StringComparison.OrdinalIgnoreCase);
        return secret ? "****" : value;
    }

    /// <summary>Loads every group of settings, one line each, then the environment values with secrets hidden.</summary>
    public static string ConfigCheck(Func<string, string?> get, IReadOnlyDictionary<string, string?> shown)
    {
        var sb = new StringBuilder();
        int problems = 0;
        problems += Group(sb, "observability", () => { ObsSettings o = ObsSettings.From(get); return $"window {o.Window}, sample every {o.SampleEvery}"; });
        problems += Group(sb, "guard", () => { GuardSettings g = GuardSettings.From(get); return $"mode {g.Mode}, {g.AllowedHosts.Count} allowed host(s), {g.Tenants.Count} tenant(s)"; });
        problems += Group(sb, "cost", () => { CostSettings c = CostSettings.From(get); return $"cache {(c.Cache ? "on" : "off")}, cascade {(c.Cascade ? "to " + c.LargeModel : "off")}"; });
        problems += Group(sb, "release", () =>
        {
            ReleaseSettings r = ReleaseSettings.From(get);
            return $"max regressions {r.MaxRegressions}, min pass rate {Pct(r.MinPassRate)}%, max drop {Pct(r.MaxDrop)} points, min cases {r.MinCases}";
        });
        foreach (var (name, value) in shown) sb.Append($"env   {name,-22} {Shown(name, value)}\n");
        sb.Append(problems == 0 ? "RESULT: ok\n" : $"RESULT: {problems} problem(s)\n");
        return sb.ToString();
    }

    private static int Group(StringBuilder sb, string name, Func<string> load)
    {
        try
        {
            sb.Append($"ok    {name,-14} {load()}\n");
            return 0;
        }
        catch (ArgumentException e)
        {
            sb.Append($"FAIL  {name,-14} {e.Message}\n");
            return 1;
        }
    }

    internal static long Pct(double x) => (long)Math.Round(x * 100, MidpointRounding.AwayFromZero);

    /// <summary>The line of the <c>version</c> command, from the two environment values the build sets.</summary>
    public static string Version(string? version, string? commit) =>
        $"ship-desk {(string.IsNullOrWhiteSpace(version) ? "dev" : version.Trim())} commit {(string.IsNullOrWhiteSpace(commit) ? "unknown" : commit.Trim())}\n";
}

/// <param name="Go">true: the new version may go out</param>
/// <param name="Reasons">why not (empty when Go)</param>
public sealed record ReleaseDecision(bool Go, IReadOnlyList<string> Reasons);

/// <summary>
/// THE LAB OF CHAPTER 19. The last question before a new version goes out: yes or no, and why. The answer comes from two
/// evaluation reports (chapter 15): the version that runs now (the baseline) and the new one (the candidate). A "no" must
/// name every reason, so that a person can fix them all in one go.
///
/// Use <see cref="EvalCompare.Compare"/> for the numbers. Check five rules and collect a reason for each rule that fails, in
/// THIS order, with THESE words (numbers are whole numbers, rounded half away from zero, as <c>Pct</c> does):
///   1. too few cases: the candidate has fewer cases than MinCases.   "too few cases: 3 (need at least 10)"
///   2. removed cases: some baseline case is not in the candidate (deleting a failing case must not pass a release).
///      "cases removed: a, b"  (ids in the order of Diff.Removed)
///   3. regressions: more of them than MaxRegressions.                "2 regression(s): a, b"
///   4. pass rate: the candidate rate is below MinPassRate.           "pass rate 70% is below the minimum 80%"
///   5. drop: baseline rate minus candidate rate is more than MaxDrop (allow a rounding error of 1e-9).
///      "pass rate fell by 12 points (limit 5)"
/// The decision is "go" only when there is no reason.
/// </summary>
public static class ReleaseGate
{
    public static ReleaseDecision Decide(EvalReport baseline, EvalReport candidate, ReleaseSettings settings)
    {
        EvalCompare.Diff diff = EvalCompare.Compare(baseline, candidate);
        var reasons = new List<string>();
        if (candidate.Total < settings.MinCases) reasons.Add($"too few cases: {candidate.Total} (need at least {settings.MinCases})");
        if (diff.Removed.Count > 0) reasons.Add("cases removed: " + string.Join(", ", diff.Removed));
        if (diff.Regressions.Count > settings.MaxRegressions) reasons.Add($"{diff.Regressions.Count} regression(s): " + string.Join(", ", diff.Regressions));
        if (diff.CandidateRate < settings.MinPassRate)
            reasons.Add($"pass rate {ReleaseCheck.Pct(diff.CandidateRate)}% is below the minimum {ReleaseCheck.Pct(settings.MinPassRate)}%");
        double fall = diff.BaseRate - diff.CandidateRate;
        if (fall > settings.MaxDrop + 1e-9) reasons.Add($"pass rate fell by {ReleaseCheck.Pct(fall)} points (limit {ReleaseCheck.Pct(settings.MaxDrop)})");
        return new ReleaseDecision(reasons.Count == 0, reasons);
    }
}
