namespace CostMeter;

/// <summary>
/// Refuses a call BEFORE it is made if the tenant could go over its daily budget.
/// It uses the worst case, so the budget holds even when the answer is as long as allowed.
/// </summary>
public sealed class BudgetGuard(Ledger ledger, decimal dailyBudget, TimeProvider clock)
{
    public void Check(string tenant, decimal worstCase)
    {
        decimal spent = ledger.SpentOn(tenant, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        if (spent + worstCase > dailyBudget)
        {
            throw new BudgetExceededException(tenant, spent, worstCase, dailyBudget);
        }
    }
}
