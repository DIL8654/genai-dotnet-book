using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// Turns real runs into the next evaluation cases. Every bad run is picked, because that is where the system taught us
/// something. Of the other runs, about one in <c>every</c> is picked, chosen by a hash of the trace id so that the same
/// traces are picked every time. A draft is NOT a test yet: a person reads it and adds the checks.
/// </summary>
public static class Sampler
{
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static List<Trace> Pick(IEnumerable<Trace> traces, int every)
    {
        var picked = new List<Trace>();
        foreach (Trace t in traces)
        {
            if (!Usable(t)) continue;
            if (t.Bad || (every > 0 && ((StableHash(t.Id) % every) + every) % every == 0)) picked.Add(t);
        }
        return picked;
    }

    /// <summary>A run we cannot turn into a case has no question (a resumed run does not keep its question).</summary>
    public static bool Usable(Trace t) => t.Question.Trim().Length > 0 && t.Question != "(resumed)";

    /// <summary>The same on every machine and every run: 31 times the hash so far, plus the next character.</summary>
    public static int StableHash(string s)
    {
        int h = 0;
        unchecked
        {
            foreach (char c in s) h = 31 * h + c;
        }
        return h;
    }

    /// <summary>
    /// One line of the evaluation file (the format of chapter 15). A run that ended well gets the route, the status and the
    /// tools it used, as "what happened is what we want, until a person says otherwise". A run that went wrong gets only the
    /// question: nobody should copy a failure in as the right answer.
    /// </summary>
    public static string Draft(Trace t)
    {
        bool good = t.Status is "DONE" or "REFUSED";
        var sb = new StringBuilder($"{{\"id\":{Q("sample-" + t.Id)},\"tenant\":{Q(t.Tenant)},\"question\":{Q(t.Question)}");
        sb.Append(t.Bad ? ",\"tags\":[\"sampled\",\"review\",\"bad-run\"]" : ",\"tags\":[\"sampled\",\"review\"]");
        if (good)
        {
            if (t.Route.Trim().Length > 0) sb.Append(",\"route\":").Append(Q(t.Route));
            sb.Append(",\"status\":").Append(Q(t.Status));
            List<string> tools = t.ToolNames.Distinct().ToList();
            if (tools.Count > 0) sb.Append(",\"tools_called\":[").Append(string.Join(",", tools.Select(Q))).Append(']');
        }
        return sb.Append('}').ToString();
    }

    private static string Q(string s) => JsonSerializer.Serialize(s, Plain);
}
