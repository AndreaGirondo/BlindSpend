using BlindSpend.Domain.Categories;
using BlindSpend.Domain.Transactions;

namespace BlindSpend.Application.Persistence;

// Implemented with EF Core in Infrastructure. Changes are saved by IUnitOfWork.
public interface ITransactionRepository
{
    // Transactions of one account booked between from and to, both inclusive.
    Task<IReadOnlyList<Transaction>> GetByAccountAsync(
        Guid accountId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<Transaction?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    // All accounts, booked between from and to (both inclusive), newest first. Read-only.
    Task<IReadOnlyList<Transaction>> GetByPeriodAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    // Tracked: categorised by one of these levels, e.g. to re-check ML.NET and AI guesses against a new rule.
    Task<IReadOnlyList<Transaction>> GetByCategorySourcesAsync(
        IReadOnlyCollection<CategorySource> sources, CancellationToken cancellationToken);

    // Transactions no level of the categorisation chain has handled yet (CategorySource is null).
    Task<IReadOnlyList<Transaction>> GetUncategorisedAsync(CancellationToken cancellationToken);

    // Training data for the ML.NET classifier: categorised by the aggregator, the MCC, a rule or the user.
    // Never ML or AI categories, so the model does not learn from its own guesses.
    Task<IReadOnlyList<Transaction>> GetTrainingSetAsync(CancellationToken cancellationToken);

    void Add(Transaction transaction);

    void Remove(Transaction transaction);
}
