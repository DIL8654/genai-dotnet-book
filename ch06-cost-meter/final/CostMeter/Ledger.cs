using System.Globalization;
using System.Text.Json;

namespace CostMeter;

/// <summary>Every call that was made, in memory. LedgerFile keeps it between runs.</summary>
public sealed class Ledger(IEnumerable<Entry>? existing = null)
{
    private readonly List<Entry> _entries = [.. existing ?? []];

    public IReadOnlyList<Entry> Entries => _entries;

    public void Add(Entry entry) => _entries.Add(entry);

    /// <summary>What one tenant has spent on one UTC day.</summary>
    public decimal SpentOn(string tenant, DateOnly day) =>
        _entries
            .Where(e => e.Tenant == tenant && DateOnly.FromDateTime(e.At.UtcDateTime) == day)
            .Sum(e => e.Cost);
}

/// <summary>Keeps the ledger between runs, one JSON object per line. Appending a line never rewrites old ones.</summary>
public static class LedgerFile
{
    public static void Append(string file, Entry e)
    {
        var line = new Dictionary<string, object>
        {
            ["at"] = e.At.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            ["tenant"] = e.Tenant,
            ["requestId"] = e.RequestId,
            ["model"] = e.Model,
            ["inputTokens"] = e.InputTokens,
            ["outputTokens"] = e.OutputTokens,
            ["cost"] = e.Cost.ToString(CultureInfo.InvariantCulture),
        };
        File.AppendAllText(file, JsonSerializer.Serialize(line) + "\n");
    }

    public static List<Entry> Load(string file)
    {
        var entries = new List<Entry>();
        if (!File.Exists(file))
        {
            return entries;
        }
        foreach (string line in File.ReadLines(file).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            using JsonDocument doc = JsonDocument.Parse(line);
            JsonElement n = doc.RootElement;
            entries.Add(new Entry(
                DateTimeOffset.Parse(n.GetProperty("at").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                n.GetProperty("tenant").GetString()!,
                n.GetProperty("requestId").GetString()!,
                n.GetProperty("model").GetString()!,
                n.GetProperty("inputTokens").GetInt64(),
                n.GetProperty("outputTokens").GetInt64(),
                decimal.Parse(n.GetProperty("cost").GetString()!, CultureInfo.InvariantCulture)));
        }
        return entries;
    }
}
