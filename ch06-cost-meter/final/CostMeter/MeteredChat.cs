using Microsoft.Extensions.AI;

namespace CostMeter;

/// <summary>
/// Every model call goes through here. Before the call: estimate the worst case and check the budget.
/// After the call: take the provider's token counts, work out the cost and write it to the ledger.
/// </summary>
public sealed class MeteredChat(
    IChatClient model, string modelName, Price price, int maxOutputTokens,
    Ledger ledger, BudgetGuard guard, TimeProvider clock)
{
    /// <summary>The answer, and what it cost. Source says whether the token counts were reported or estimated.</summary>
    public sealed record Answer(string Text, Usage Usage, decimal Cost, string Source);

    public async Task<Answer> AskAsync(string tenant, string system, string user, CancellationToken ct = default)
    {
        decimal worst = CostCalculator.WorstCase(system + user, maxOutputTokens, price);
        guard.Check(tenant, worst); // throws BudgetExceededException, and no model call is made

        ChatResponse response = await model.GetResponseAsync(
            [new ChatMessage(ChatRole.System, system), new ChatMessage(ChatRole.User, user)],
            new ChatOptions { Temperature = 0.2f, MaxOutputTokens = maxOutputTokens },
            ct);

        // Some servers report zero when they report nothing. Treat zero input as "not reported".
        bool reported = response.Usage is { InputTokenCount: > 0, OutputTokenCount: not null };
        Usage usage = reported
            ? new Usage(response.Usage!.InputTokenCount!.Value, response.Usage.OutputTokenCount!.Value)
            : new Usage(CostCalculator.EstimateTokens(system + user), CostCalculator.EstimateTokens(response.Text));
        decimal cost = CostCalculator.Cost(usage, price);

        ledger.Add(new Entry(clock.GetUtcNow(), tenant, Guid.NewGuid().ToString("N")[..8], modelName,
            usage.InputTokens, usage.OutputTokens, cost));
        return new Answer(response.Text, usage, cost, reported ? "reported" : "estimated");
    }
}
