namespace BlindSpend.Application.Assistant;

// Exact income minus expenses: rounded by PrivacyFilter before the AI sees it.
// Currency is null when there is no transaction in the period.
public sealed record MarginResult(string Period, decimal Margin, string? Currency) : BudgetResult;
