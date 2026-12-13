using System.Text.Json;

namespace AgentDesk;

/// <summary>
/// A tiny ticket system for the chapter, kept in memory. It stands in for your real one (Jira, Zendesk and so on).
/// Every lookup needs a tenant, so a ticket of one tenant is invisible to another.
/// </summary>
public sealed class TicketBook(IEnumerable<TicketBook.Ticket> start)
{
    public sealed record Ticket(string Id, string Tenant, string Subject, string Status);

    private readonly List<Ticket> _tickets = start.ToList();
    private int _next = 5000;

    /// <summary>Reads samples/tickets.json: an array of {id, tenant, subject, status}.</summary>
    public static TicketBook Load(string file)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
        var list = doc.RootElement.EnumerateArray().Select(e => new Ticket(
            e.GetProperty("id").GetString()!, e.GetProperty("tenant").GetString()!,
            e.GetProperty("subject").GetString()!, e.GetProperty("status").GetString()!)).ToList();
        return new TicketBook(list);
    }

    public Ticket? Find(string tenant, string id) =>
        _tickets.FirstOrDefault(t => t.Tenant == tenant && string.Equals(t.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    public Ticket Create(string tenant, string subject)
    {
        var t = new Ticket($"T-{_next++}", tenant, subject.Trim(), "open");
        _tickets.Add(t);
        return t;
    }

    public int Count(string tenant) => _tickets.Count(t => t.Tenant == tenant);
}
