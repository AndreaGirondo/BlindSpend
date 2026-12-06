namespace BlindSpend.Application.Persistence;

// Aggregates computed by the database. Implemented with EF Core in Infrastructure.
public interface IBudgetQueries
{
    // Money spent (a positive total) in these categories between from and to, both inclusive.
    Task<AmountAggregate> GetSpendingAsync(
        IReadOnlyCollection<Guid> categoryIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    // Spending per category between from and to, both inclusive. Only categories with expenses.
    Task<IReadOnlyList<CategorySpending>> GetSpendingByCategoryAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken);

    // Income minus expenses between from and to, both inclusive.
    Task<AmountAggregate> GetNetAmountAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
}
