namespace BlindSpend.Application.Persistence;

// A SUM computed by the database, with how many transactions it covers and in which currencies.
// The count lets PrivacyFilter withhold a "total" that is really one or two transactions.
public sealed record AmountAggregate(decimal Total, int TransactionCount, IReadOnlyList<string> Currencies);
