using System.Text.Json;

namespace CostMeter;

/// <summary>Prices per model, loaded from prices.json. A model with no price is an error, never a silent zero.</summary>
public sealed class PriceTable(IReadOnlyDictionary<string, Price> prices)
{
    public static PriceTable Load(string file)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
        var map = new Dictionary<string, Price>();
        foreach (JsonProperty model in doc.RootElement.GetProperty("models").EnumerateObject())
        {
            map[model.Name] = new Price(
                model.Value.GetProperty("inputPerMillion").GetDecimal(),
                model.Value.GetProperty("outputPerMillion").GetDecimal());
        }
        return new PriceTable(map);
    }

    public Price PriceFor(string model) =>
        prices.TryGetValue(model, out Price? price)
            ? price
            : throw new ArgumentException($"No price for model '{model}'. Add it to prices.json.");
}
