using BlindSpend.Application.Persistence;
using BlindSpend.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace BlindSpend.Infrastructure.Persistence;

// SUM computed by PostgreSQL: individual transactions never leave the database for these questions.
public class BudgetQueries(AppDbContext context) : IBudgetQueries
{
    public async Task<AmountAggregate> GetSpendingAsync(
        IReadOnlyCollection<Guid> categoryIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var expenses = await AggregateAsync(
            context.Transactions.Where(t => t.CategoryId != null && categoryIds.Contains(t.CategoryId.Value)
                && t.BookingDate >= from && t.BookingDate <= to
                && t.Amount < 0),
            cancellationToken);

        // Expenses are negative amounts: spending is reported as a positive number.
        return expenses with { Total = -expenses.Total };
    }

    public async Task<IReadOnlyList<CategorySpending>> GetSpendingByCategoryAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var rows = await context.Transactions
            .Where(t => t.BookingDate >= from && t.BookingDate <= to && t.Amount < 0)
            .GroupBy(t => t.CategoryId)
            .Select(g => new { CategoryId = g.Key, Total = -g.Sum(t => t.Amount) })
            .OrderByDescending(r => r.Total)
            .ToListAsync(cancellationToken);

        return rows.Select(r => new CategorySpending(r.CategoryId, r.Total)).ToList();
    }

    public Task<AmountAggregate> GetNetAmountAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        AggregateAsync(context.Transactions.Where(t => t.BookingDate >= from && t.BookingDate <= to), cancellationToken);

    // One SQL query: total, count and currencies, grouped by currency.
    private static async Task<AmountAggregate> AggregateAsync(IQueryable<Transaction> query, CancellationToken cancellationToken)
    {
        var perCurrency = await query
            .GroupBy(t => t.Currency)
            .Select(g => new { Currency = g.Key, Total = g.Sum(t => t.Amount), Count = g.Count() })
            .ToListAsync(cancellationToken);

        return new AmountAggregate(
            perCurrency.Sum(r => r.Total),
            perCurrency.Sum(r => r.Count),
            perCurrency.Select(r => r.Currency).Order(StringComparer.Ordinal).ToList());
    }
}
