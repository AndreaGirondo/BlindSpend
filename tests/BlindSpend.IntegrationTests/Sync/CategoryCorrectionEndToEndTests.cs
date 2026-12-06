using BlindSpend.Application.Categorisation;
using BlindSpend.Application.Sync;
using BlindSpend.Domain.Categories;
using BlindSpend.Domain.Transactions;
using BlindSpend.Infrastructure.BankData.Fake;
using BlindSpend.Infrastructure.Persistence;
using BlindSpend.Infrastructure.Persistence.Repositories;
using BlindSpend.Infrastructure.Persistence.Seed;
using BlindSpend.IntegrationTests.Persistence;
using BlindSpend.IntegrationTests.TestDoubles;
using Microsoft.EntityFrameworkCore;

namespace BlindSpend.IntegrationTests.Sync;

// A user correction on a real PostgreSQL: User category, rule created, similar transactions categorised.
[Collection(PostgresCollection.Name)]
public class CategoryCorrectionEndToEndTests(PostgresFixture fixture)
{
    private const string MarketPattern = "MARCHE BIO"; // from the merchant name "Marche Bio"

    private static readonly DateOnly Today = new(2026, 11, 29);

    private readonly string _providerName = "Fake-" + TestData.UniqueId()[..8];

    private async Task SyncAndCategoriseAsync()
    {
        await using var context = fixture.CreateContext();
        var bank = new RenamedBankDataProvider(new FakeDataProvider(FixedTimeProvider.On(Today)), _providerName);
        await new SyncService(bank, new AccountRepository(context), new TransactionRepository(context), new UnitOfWork(context))
            .SyncAsync(Today.AddDays(-89), Today, CancellationToken.None);
        await Categorisation(context).CategoriseAsync(CancellationToken.None);
    }

    private static CategorisationService Categorisation(AppDbContext context) =>
        new(new TransactionRepository(context), new CategorisationDataRepository(context), new NeverPredictingClassifier(), new NeverSuggestingAi(), new UnitOfWork(context));

    private async Task<CategoryCorrectionResult> CorrectAsync(Guid transactionId, Guid categoryId)
    {
        await using var context = fixture.CreateContext();
        var service = new CategoryCorrectionService(
            new TransactionRepository(context),
            new CategoryRepository(context),
            new CategoryRuleRepository(context),
            new CategorisationDataRepository(context),
            new UnitOfWork(context),
            Categorisation(context));
        return await service.CorrectAsync(transactionId, categoryId, CancellationToken.None);
    }

    private async Task<List<Transaction>> MarketTransactionsAsync()
    {
        await using var context = fixture.CreateContext();
        return await context.Transactions
            .Where(t => t.Provider == _providerName && t.RawLabel.Contains("MARCHE BIO"))
            .OrderBy(t => t.BookingDate)
            .ToListAsync();
    }

    // Rules apply to every transaction in the shared database: never leave one behind.
    private async Task DeleteMarketRuleAsync()
    {
        await using var context = fixture.CreateContext();
        await context.CategoryRules.Where(r => r.Pattern == MarketPattern).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task CorrectAsync_OneMarketPayment_CreatesRuleAndCategorisesTheOthers()
    {
        // Arrange
        await SyncAndCategoriseAsync();
        var market = await MarketTransactionsAsync();
        Assert.True(market.Count >= 2, "The fake bank should return several market payments.");
        Assert.All(market, t => Assert.Null(t.CategorySource));

        try
        {
            // Act
            var result = await CorrectAsync(market[0].Id, ReferenceData.CategoryIds.Groceries);

            // Assert
            Assert.Equal(CorrectionOutcome.Corrected, result.Outcome);
            Assert.True(result.RuleCreated);

            var after = await MarketTransactionsAsync();
            var corrected = after.Single(t => t.Id == market[0].Id);
            Assert.Equal(CategorySource.User, corrected.CategorySource);
            Assert.All(after.Where(t => t.Id != market[0].Id), t =>
            {
                Assert.Equal(ReferenceData.CategoryIds.Groceries, t.CategoryId);
                Assert.Equal(CategorySource.Rule, t.CategorySource);
            });

            await using var context = fixture.CreateContext();
            var rule = await context.CategoryRules.SingleAsync(r => r.Pattern == MarketPattern);
            Assert.Equal(ReferenceData.CategoryIds.Groceries, rule.CategoryId);
        }
        finally
        {
            await DeleteMarketRuleAsync();
        }
    }

    [Fact]
    public async Task CorrectAsync_SameMerchantCorrectedAgain_UpdatesTheRuleWithoutDuplicate()
    {
        // Arrange
        await SyncAndCategoriseAsync();
        var market = await MarketTransactionsAsync();

        try
        {
            await CorrectAsync(market[0].Id, ReferenceData.CategoryIds.Groceries);

            // Act: the user changes their mind on another payment at the same market.
            var result = await CorrectAsync(market[1].Id, ReferenceData.CategoryIds.Shopping);

            // Assert
            Assert.False(result.RuleCreated);

            await using var context = fixture.CreateContext();
            var rule = await context.CategoryRules.SingleAsync(r => r.Pattern == MarketPattern);
            Assert.Equal(ReferenceData.CategoryIds.Shopping, rule.CategoryId);

            // The first correction is a User category: the new rule never overwrites it.
            var first = await context.Transactions.SingleAsync(t => t.Id == market[0].Id);
            Assert.Equal(ReferenceData.CategoryIds.Groceries, first.CategoryId);
            Assert.Equal(CategorySource.User, first.CategorySource);
        }
        finally
        {
            await DeleteMarketRuleAsync();
        }
    }

    [Fact]
    public async Task CorrectAsync_UnknownCategory_ChangesNothing()
    {
        // Arrange
        await SyncAndCategoriseAsync();
        var market = await MarketTransactionsAsync();

        // Act
        var result = await CorrectAsync(market[0].Id, Guid.CreateVersion7());

        // Assert
        Assert.Equal(CorrectionOutcome.CategoryNotFound, result.Outcome);
        Assert.All(await MarketTransactionsAsync(), t => Assert.Null(t.CategorySource));
        await using var context = fixture.CreateContext();
        Assert.False(await context.CategoryRules.AnyAsync(r => r.Pattern == MarketPattern));
    }

    [Fact]
    public async Task CategoryRules_DuplicatePattern_IsRejectedByTheDatabase()
    {
        // Arrange
        var pattern = "RULE-" + TestData.UniqueId()[..8];
        await using (var context = fixture.CreateContext())
        {
            context.CategoryRules.Add(new CategoryRule(pattern, ReferenceData.CategoryIds.Housing));
            await context.SaveChangesAsync();
        }

        try
        {
            // Act
            await using var secondContext = fixture.CreateContext();
            secondContext.CategoryRules.Add(new CategoryRule(pattern.ToLowerInvariant(), ReferenceData.CategoryIds.Groceries));
            var act = () => secondContext.SaveChangesAsync();

            // Assert: patterns are stored uppercase, so a lowercase duplicate is still a duplicate.
            await Assert.ThrowsAsync<DbUpdateException>(act);
        }
        finally
        {
            await using var cleanup = fixture.CreateContext();
            await cleanup.CategoryRules.Where(r => r.Pattern == pattern).ExecuteDeleteAsync();
        }
    }
}
