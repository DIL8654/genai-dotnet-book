namespace AgentDesk;

/// <summary>The three tools of this chapter. Each is a few lines, because the safety is in the loop, not in the tool.</summary>
public static class Tools
{
    private static string Need(IReadOnlyDictionary<string, string> args, string name) =>
        args.TryGetValue(name, out string? v) && !string.IsNullOrWhiteSpace(v)
            ? v
            : throw new ArgumentException($"missing argument \"{name}\"");

    /// <summary>Answers a product question from the knowledge base: chapter 10's whole answer flow, used as one tool.</summary>
    public static ITool AskKb(AnswerFlow flow) => new FuncTool("ask_kb",
        "Answers a question about how the product works, from the knowledge base, with sources.",
        ["question"], false,
        async (args, ctx) =>
        {
            AnswerFlow.Answer a = await flow.AskAsync(ctx.Tenant, "agent-" + ctx.RunId, Need(args, "question"));
            if (a.Status == AnswerFlow.Status.NotFound) return AnswerFlow.NotFoundText;
            string files = "[" + string.Join(", ", a.Cited.Select(s => s.Hit.Chunk.Source).Distinct()) + "]";
            return a.Text + (a.Status == AnswerFlow.Status.Uncited ? "\n(Warning: this answer cites no source.)" : "\nSources: " + files);
        });

    /// <summary>Reads one ticket of the signed-in tenant. Read only, so no approval.</summary>
    public static ITool LookupTicket(TicketBook book) => new FuncTool("lookup_ticket",
        "Shows the subject and status of one support ticket, by its id such as T-1001.",
        ["id"], false,
        (args, ctx) =>
        {
            string id = Need(args, "id");
            TicketBook.Ticket? t = book.Find(ctx.Tenant, id);
            return Task.FromResult(t is null
                ? $"No ticket {id} for this customer."
                : $"{t.Id}: {t.Subject} (status: {t.Status})");
        });

    /// <summary>Opens a new ticket. It changes something, so a person must approve it.</summary>
    public static ITool CreateTicket(TicketBook book) => new FuncTool("create_ticket",
        "Opens a new support ticket with a short subject.",
        ["subject"], true,
        (args, ctx) =>
        {
            TicketBook.Ticket t = book.Create(ctx.Tenant, Need(args, "subject"));
            return Task.FromResult($"Created {t.Id}: {t.Subject} (status: {t.Status})");
        });
}
