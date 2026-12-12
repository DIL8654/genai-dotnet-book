using System.Globalization;
using System.Text;

namespace CostMeter;

/// <summary>Turns ledger entries into a table: calls, tokens and cost per tenant. Optionally re-prices them on another model.</summary>
public static class Report
{
    /// <param name="asModel">May be null. If set, the last column shows what the same tokens would cost on that model.</param>
    public static string Render(IEnumerable<Entry> entries, PriceTable prices, string? asModel)
    {
        Price? alt = asModel is null ? null : prices.PriceFor(asModel);
        var text = new StringBuilder();
        text.AppendLine(Row("Tenant", "Calls", "Input", "Output", "Cost (USD)", asModel is null ? null : "As " + asModel));

        long calls = 0, input = 0, output = 0;
        decimal total = 0, totalAlt = 0;
        foreach (var group in entries.GroupBy(e => e.Tenant).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            long gi = group.Sum(e => e.InputTokens), go = group.Sum(e => e.OutputTokens);
            decimal cost = group.Sum(e => e.Cost);
            decimal altCost = alt is null ? 0 : CostCalculator.Cost(new Usage(gi, go), alt);
            text.AppendLine(Row(group.Key, group.Count().ToString(), gi.ToString(), go.ToString(), Money(cost), alt is null ? null : Money(altCost)));
            calls += group.Count(); input += gi; output += go; total += cost; totalAlt += altCost;
        }
        text.AppendLine(Row("TOTAL", calls.ToString(), input.ToString(), output.ToString(), Money(total), alt is null ? null : Money(totalAlt)));
        return text.ToString();
    }

    public static string Money(decimal value) =>
        Math.Round(value, 6, MidpointRounding.AwayFromZero).ToString("F6", CultureInfo.InvariantCulture);

    private static string Row(string tenant, string calls, string input, string output, string cost, string? alt) =>
        $"{tenant,-12} {calls,6} {input,10} {output,10} {cost,14}" + (alt is null ? "" : $" {alt,20}");
}
