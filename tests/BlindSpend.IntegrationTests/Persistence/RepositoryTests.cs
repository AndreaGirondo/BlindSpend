using BlindSpend.Domain.Transactions;
using BlindSpend.Infrastructure.Persistence;
using BlindSpend.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BlindSpend.IntegrationTests.Persistence;

[Collection(PostgresCollection.Name)]
public class RepositoryTests(PostgresFixture fixture)
{
    private async Task<Guid> SaveAccountAsync()
    {
        await using var context = fixture.CreateContext();
        var account = TestData.Account();
        context.Accounts.Add(account);
        await context.SaveChangesAsync();
        return account.Id;
    }

    // ---- AccountRepository ----

    [Fact]
    public async Task GetByExternalIdAsync_ExistingAccount_ReturnsIt()
    {
        // Arrange
        var accountId = await SaveAccountAsync();
        await using var context = fixture.CreateContext();
        var saved = await context.Accounts.SingleAsync(a => a.Id == accountId);
        var repository = new AccountRepository(context);

        // Act
        var found = await repository.GetByExternalIdAsync(saved.Provider, saved.ExternalId, CancellationToken.None);

        // Assert
        Assert.NotNull(found);
        Assert.Equal(accountId, found.Id);
    }

    [Fact]
    public async Task GetByExternalIdAsync_SameExternalIdOtherProvider_ReturnsNull()
    {
        // Arrange
        var accountId = await SaveAccountAsync();
        await using var context = fixture.CreateContext();
        var saved = await context.Accounts.SingleAsync(a => a.Id == accountId);
        var repository = new AccountRepository(context);

        // Act
        var found = await repository.GetByExternalIdAsync("Tink", saved.ExternalId, CancellationToken.None);

        // Assert: the deduplication key is (Provider, ExternalId), not ExternalId alone.
        Assert.Null(found);
    }

    [Fact]
    public async Task Add_ThenUnitOfWorkSave_PersistsAccount()
    {
        // Arrange
        var account = TestData.Account();
        await using (var context = fixture.CreateContext())
        {
            var repository = new AccountRepository(context);

            // Act
            repository.Add(account);
            await new UnitOfWork(context).SaveChangesAsync(CancellationToken.None);
        }

        // Assert
        await using var readContext = fixture.CreateContext();
        Assert.True(await readContext.Accounts.AnyAsync(a => a.Id == account.Id));
    }

    [Fact]
    public async Task Add_WithoutUnitOfWorkSave_PersistsNothing()
    {
        // Arrange
        var account = TestData.Account();
        await using (var context = fixture.CreateContext())
        {
            // Act: repositories only track changes; saving is the unit of work's job.
            new AccountRepository(context).Add(account);
        }

        // Assert
        await using var readContext = fixture.CreateContext();
        Assert.False(await readContext.Accounts.AnyAsync(a => a.Id == account.Id));
    }

    // ---- TransactionRepository ----

    [Fact]
    public async Task GetByAccountAsync_DateRange_ReturnsOnlyThatAccountInsideRangeInclusive()
    {
        // Arrange
        var accountId = await SaveAccountAsync();
        var otherAccountId = await SaveAccountAsync();
        var from = new DateOnly(2026, 11, 10);
        var to = new DateOnly(2026, 11, 20);

        await using (var context = fixture.CreateContext())
        {
            context.Transactions.AddRange(
                TestData.Transaction(accountId, externalId: "before", bookingDate: from.AddDays(-1)),
                TestData.Transaction(accountId, externalId: "on-from", bookingDate: from),
                TestData.Transaction(accountId, externalId: "inside", bookingDate: new DateOnly(2026, 11, 15)),
                TestData.Transaction(accountId, externalId: "on-to", bookingDate: to),
                TestData.Transaction(accountId, externalId: "after", bookingDate: to.AddDays(1)),
                TestData.Transaction(otherAccountId, externalId: "other-account", bookingDate: new DateOnly(2026, 11, 15)));
            await context.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateContext();
        var repository = new TransactionRepository(readContext);

        // Act
        var found = await repository.GetByAccountAsync(accountId, from, to, CancellationToken.None);

        // Assert
        Assert.Equal(new[] { "on-from", "inside", "on-to" }, found.Select(t => t.ExternalId));
    }

    [Fact]
    public async Task GetByAccountAsync_ReturnedTransactions_AreTrackedSoChangesAreSaved()
    {
        // Arrange
        var accountId = await SaveAccountAsync();
        var transaction = TestData.Transaction(accountId, status: TransactionStatus.Pending);
        await using (var context = fixture.CreateContext())
        {
            context.Transactions.Add(transaction);
            await context.SaveChangesAsync();
        }

        // Act: the sync marks loaded transactions as booked, then saves once.
        await using (var context = fixture.CreateContext())
        {
            var loaded = await new TransactionRepository(context)
                .GetByAccountAsync(accountId, transaction.BookingDate, transaction.BookingDate, CancellationToken.None);
            Assert.Single(loaded).Book(-46.75m, new DateOnly(2026, 11, 30));
            await new UnitOfWork(context).SaveChangesAsync(CancellationToken.None);
        }

        // Assert
        await using var readContext = fixture.CreateContext();
        var saved = await readContext.Transactions.SingleAsync(t => t.Id == transaction.Id);
        Assert.Equal(TransactionStatus.Booked, saved.Status);
        Assert.Equal(-46.75m, saved.Amount);
        Assert.Equal(new DateOnly(2026, 11, 30), saved.ValueDate);
    }

    [Fact]
    public async Task Remove_ThenUnitOfWorkSave_DeletesTransaction()
    {
        // Arrange
        var accountId = await SaveAccountAsync();
        var transaction = TestData.Transaction(accountId, status: TransactionStatus.Pending);
        await using (var context = fixture.CreateContext())
        {
            context.Transactions.Add(transaction);
            await context.SaveChangesAsync();
        }

        // Act
        await using (var context = fixture.CreateContext())
        {
            var repository = new TransactionRepository(context);
            var loaded = await repository.GetByAccountAsync(
                accountId, transaction.BookingDate, transaction.BookingDate, CancellationToken.None);
            repository.Remove(Assert.Single(loaded));
            await new UnitOfWork(context).SaveChangesAsync(CancellationToken.None);
        }

        // Assert
        await using var readContext = fixture.CreateContext();
        Assert.False(await readContext.Transactions.AnyAsync(t => t.Id == transaction.Id));
    }
}
