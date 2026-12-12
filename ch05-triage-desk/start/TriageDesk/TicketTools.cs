using System.ComponentModel;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace TriageDesk;

/// <summary>
/// The tools the model may ask for. Both only READ, and both work on made-up data.
/// A tool is ordinary code. The model sees only its name and its description.
/// Bad input returns a message, not an exception, so the model can fix its request.
/// </summary>
public sealed partial class TicketTools
{
    private sealed record Customer(string Name, string Plan, int Seats, string Status, string Renews);

    private sealed record Ticket(string Id, string Title, string Priority);

    private static readonly Dictionary<string, Customer> Customers = new()
    {
        ["c-1001"] = new("Fjordline Oslo AS", "Business", 25, "active", "2027-01-15"),
        ["c-1002"] = new("Nordlys Bakery", "Starter", 3, "active", "2027-03-01"),
        ["c-1003"] = new("Havn Logistics", "Enterprise", 400, "payment overdue", "2026-12-31"),
    };

    private static readonly Dictionary<string, Ticket[]> OpenTickets = new()
    {
        ["c-1001"] = [new("T-501", "SSO login loop", "high")],
        ["c-1003"] =
        [
            new("T-488", "Invoice 2214 does not match order", "normal"),
            new("T-502", "API timeouts since Monday", "urgent"),
        ],
    };

    private readonly List<string> _calls = [];

    /// <summary>Every call the model made, in order, for the audit trail and for tests.</summary>
    public IReadOnlyList<string> Calls => _calls;

    /// <summary>The allow-list: the only tools the model can reach.</summary>
    public IList<AIFunction> AsFunctions() =>
        [AIFunctionFactory.Create(GetPlan), AIFunctionFactory.Create(ListOpenTickets)];

    [Description("Look up a customer's plan, seats and account status. Input: a customer id like c-1001.")]
    public string GetPlan([Description("Customer id, like c-1001")] string customerId)
    {
        _calls.Add($"GetPlan({customerId})");
        if (Check(customerId) is { } problem)
        {
            return problem;
        }
        Customer c = Customers[customerId];
        return $"{c.Name}: {c.Plan} plan, {c.Seats} seats, status {c.Status}, renews {c.Renews}.";
    }

    [Description("List a customer's open support tickets with their priority. Input: a customer id like c-1001.")]
    public string ListOpenTickets([Description("Customer id, like c-1001")] string customerId)
    {
        _calls.Add($"ListOpenTickets({customerId})");
        if (Check(customerId) is { } problem)
        {
            return problem;
        }
        if (!OpenTickets.TryGetValue(customerId, out Ticket[]? open) || open.Length == 0)
        {
            return $"No open tickets for {customerId}.";
        }
        var text = new StringBuilder();
        foreach (Ticket t in open)
        {
            text.Append($"{t.Id} ({t.Priority}): {t.Title}\n");
        }
        return text.ToString().Trim();
    }

    private static string? Check(string? customerId)
    {
        if (customerId is null || !CustomerId().IsMatch(customerId))
        {
            return "Error: customerId must look like c-1234.";
        }
        return Customers.ContainsKey(customerId) ? null : $"Error: no customer {customerId}.";
    }

    [GeneratedRegex(@"^c-\d{4}$")]
    private static partial Regex CustomerId();
}
