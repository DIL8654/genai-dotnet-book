using System.Text.Json;

namespace IngestDesk;

/// <summary>
/// Reads a JSON file of FAQ records: [{"question": "...", "answer": "...", "product": "cloud"}, ...].
/// One record becomes one section. The question is the title, and the answer is the text.
/// </summary>
public static class JsonLoader
{
    public static List<Section> Sections(string source, string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            throw new ArgumentException($"Bad JSON in {source}: {e.Message}", e);
        }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                throw new ArgumentException($"{source}: expected a JSON array of records");
            var result = new List<Section>();
            int n = 0;
            foreach (JsonElement record in doc.RootElement.EnumerateArray())
            {
                n++;
                if (record.ValueKind != JsonValueKind.Object)
                    throw new ArgumentException($"{source}: record {n} is not an object");
                string question = Text(record, "question");
                string answer = Text(record, "answer");
                if (question.Length == 0 || answer.Length == 0)
                    throw new ArgumentException($"{source}: record {n} needs a question and an answer");
                string product = Text(record, "product");
                result.Add(new Section(question, answer, product.Length == 0 ? MarkdownLoader.DefaultProduct : product));
            }
            return result;
        }
    }

    private static string Text(JsonElement record, string name) =>
        record.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";
}
