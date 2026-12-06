namespace BlindSpend.Application.Assistant;

// Exact amount spent: PrivacyFilter rounds it, or withholds it when it covers too few transactions.
// Currency is null when there is no transaction in the period.
public sealed record SpendingResult(string Category, string Period, decimal Total, int TransactionCount, string? Currency)
    : BudgetResult;
