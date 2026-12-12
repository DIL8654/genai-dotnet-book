namespace CostMeter;

/// <summary>What a model charges, in USD per million tokens.</summary>
public sealed record Price(decimal InputPerMillion, decimal OutputPerMillion);

/// <summary>Tokens used by one call.</summary>
public sealed record Usage(long InputTokens, long OutputTokens);

/// <summary>One line of the ledger: who spent what, on which model, and when.</summary>
public sealed record Entry(
    DateTimeOffset At, string Tenant, string RequestId, string Model, long InputTokens, long OutputTokens, decimal Cost);

/// <summary>The call was refused before it was made, because it could push the tenant over its daily budget.</summary>
public sealed class BudgetExceededException(string tenant, decimal spent, decimal worstCase, decimal budget)
    : Exception($"Budget stop for {tenant}: spent {spent} today, this call could cost up to {worstCase}, daily budget is {budget} USD.");
