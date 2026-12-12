using System.Text.Json;
using System.Text.RegularExpressions;

namespace TriageDesk;

/// <summary>
/// Turns the model's text into a checked Triage.
/// Models often wrap JSON in prose or code fences, so we cut the object out first.
/// Then we check every field. We never trust the model to follow the shape.
/// </summary>
public static partial class TriageParser
{
    public static ParseResult Parse(string? modelText)
    {
        string? json = ExtractJson(modelText);
        if (json is null)
        {
            return ParseResult.Failed("No JSON object found in the reply.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            return ParseResult.Failed("The reply is not valid JSON: " + e.Message);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ParseResult.Failed("The reply must be one JSON object.");
            }

            List<string> errors = Validate(root);
            if (errors.Count > 0)
            {
                return new ParseResult(null, errors);
            }

            string? customerId = root.TryGetProperty("customerId", out JsonElement id) && id.ValueKind == JsonValueKind.String
                ? id.GetString()
                : null;
            return new ParseResult(
                new Triage(
                    root.GetProperty("category").GetString()!,
                    root.GetProperty("priority").GetString()!,
                    root.GetProperty("summary").GetString()!.Trim(),
                    root.GetProperty("needsHuman").GetBoolean(),
                    customerId),
                []);
        }
    }

    /// <summary>From the first { to the last }. Anything around it (prose, ```json fences) is dropped.</summary>
    public static string? ExtractJson(string? text)
    {
        if (text is null)
        {
            return null;
        }
        int start = text.IndexOf('{');
        int end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : null;
    }

    /// <summary>The rules. Each problem is a sentence the model can read and fix.</summary>
    public static List<string> Validate(JsonElement node)
    {
        List<string> errors = [];
        // One message per problem, written so the model can read it and fix it.
        CheckChoice(node, "category", Triage.Categories, errors);
        CheckChoice(node, "priority", Triage.Priorities, errors);

        if (!TryText(node, "summary", out string? summary) || string.IsNullOrWhiteSpace(summary))
        {
            errors.Add("summary must be a non-empty string.");
        }
        else if (summary.Trim().Length > Triage.MaxSummary)
        {
            errors.Add($"summary must be at most {Triage.MaxSummary} characters.");
        }

        if (!node.TryGetProperty("needsHuman", out JsonElement human)
            || human.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            errors.Add("needsHuman must be true or false (not a string).");
        }

        if (node.TryGetProperty("customerId", out JsonElement id) && id.ValueKind != JsonValueKind.Null
            && !(id.ValueKind == JsonValueKind.String && CustomerId().IsMatch(id.GetString()!)))
        {
            errors.Add("customerId must be null or look like c-1234.");
        }
        return errors;
    }

    private static void CheckChoice(JsonElement node, string field, string[] allowed, List<string> errors)
    {
        if (!TryText(node, field, out string? value) || !allowed.Contains(value))
        {
            errors.Add($"{field} must be one of {string.Join(", ", allowed)}.");
        }
    }

    private static bool TryText(JsonElement node, string field, out string? value)
    {
        value = null;
        if (node.TryGetProperty(field, out JsonElement element) && element.ValueKind == JsonValueKind.String)
        {
            value = element.GetString();
            return true;
        }
        return false;
    }

    [GeneratedRegex(@"^c-\d{4}$")]
    private static partial Regex CustomerId();
}
