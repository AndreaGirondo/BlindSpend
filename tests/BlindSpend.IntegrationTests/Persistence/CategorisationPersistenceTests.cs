using BlindSpend.Domain.Categories;
using BlindSpend.Infrastructure.Persistence.Repositories;
using BlindSpend.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;

namespace BlindSpend.IntegrationTests.Persistence;

[Collection(PostgresCollection.Name)]
public class CategorisationPersistenceTests(PostgresFixture fixture)
{
    // ---- Reference data inserted by the SeedReferenceData migration ----

    [Fact]
    public async Task LoadAsync_AfterMigrations_ContainsSeededCategoriesAndMccMappings()
    {
        // Arrange
        await using var context = fixture.CreateContext();
        var repository = new CategorisationDataRepository(context);

        // Act
        var data = await repository.LoadAsync(CancellationToken.None);

        // Assert
        Assert.Contains(data.Categories, c => c.Id == ReferenceData.CategoryIds.Groceries && c.Name == "Groceries");
        Assert.Contains(data.MccMappings, m => m.Mcc == "5411" && m.CategoryId == ReferenceData.CategoryIds.Groceries);
        Assert.Contains(data.MccMappings, m => m.Mcc == "5541" && m.CategoryId == ReferenceData.CategoryIds.Fuel);
    }

    [Fact]
    public async Task LoadAsync_SeededFuel_IsASubCategoryOfTransport()
    {
        // Arrange
        await using var context = fixture.CreateContext();

        // Act
        var fuel = await context.Categories.SingleAsync(c => c.Id == ReferenceData.CategoryIds.Fuel);

        // Assert
        Assert.Equal(ReferenceData.CategoryIds.Transport, fuel.ParentId);
    }

    [Fact]
    public async Task LoadAsync_NewUserRule_IsIncluded()
    {
        // Arrange
        var rule = new CategoryRule("RULE-" + TestData.UniqueId()[..8], ReferenceData.CategoryIds.Housing);
        await using (var context = fixture.CreateContext())
        {
            context.CategoryRules.Add(rule);
            await context.SaveChangesAsync();
        }

        try
        {
            await using var readContext = fixture.CreateContext();

            // Act
            var data = await new CategorisationDataRepository(readContext).LoadAsync(CancellationToken.None);

            // Assert
            Assert.Contains(data.Rules, r => r.Id == rule.Id);
        }
        finally
        {
            // Rules apply to every transaction in the shared database: never leave one behind.
            await using var cleanup = fixture.CreateContext();
            await cleanup.CategoryRules.Where(r => r.Id == rule.Id).ExecuteDeleteAsync();
        }
    }

    // ---- TransactionRepository.GetUncategorisedAsync ----

    [Fact]
    public async Task GetUncategorisedAsync_MixedTransactions_ReturnsOnlyUncategorisedOnes()
    {
        // Arrange
        var account = TestData.Account();
        var uncategorised = TestData.Transaction(account.Id);
        var categorised = TestData.Transaction(account.Id);
        categorised.AssignCategory(ReferenceData.CategoryIds.Groceries, CategorySource.Mcc);
        var userCategorised = TestData.Transaction(account.Id);
        userCategorised.SetUserCategory(ReferenceData.CategoryIds.Restaurants);

        await using (var context = fixture.CreateContext())
        {
            context.Accounts.Add(account);
            context.Transactions.AddRange(uncategorised, categorised, userCategorised);
            await context.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateContext();

        // Act
        var found = await new TransactionRepository(readContext).GetUncategorisedAsync(CancellationToken.None);

        // Assert: other tests share the database, so only this account's transactions are checked.
        var ids = found.Where(t => t.AccountId == account.Id).Select(t => t.Id).ToList();
        Assert.Equal([uncategorised.Id], ids);
    }

    // ---- TransactionRepository.GetTrainingSetAsync ----

    [Fact]
    public async Task GetTrainingSetAsync_MixedSources_ReturnsOnlyTrustedCategories()
    {
        // Arrange: one transaction per source, plus an uncategorised one.
        var account = TestData.Account();
        var bySource = new Dictionary<CategorySource, Guid>();
        await using (var context = fixture.CreateContext())
        {
            context.Accounts.Add(account);
            context.Transactions.Add(TestData.Transaction(account.Id)); // uncategorised
            foreach (var source in Enum.GetValues<CategorySource>())
            {
                var transaction = TestData.Transaction(account.Id);
                if (source == CategorySource.User)
                {
                    transaction.SetUserCategory(ReferenceData.CategoryIds.Groceries);
                }
                else
                {
                    transaction.AssignCategory(ReferenceData.CategoryIds.Groceries, source);
                }

                context.Transactions.Add(transaction);
                bySource[source] = transaction.Id;
            }

            await context.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateContext();

        // Act
        var trainingSet = await new TransactionRepository(readContext).GetTrainingSetAsync(CancellationToken.None);

        // Assert: never ML or AI guesses, so the model does not learn from itself.
        var ids = trainingSet.Where(t => t.AccountId == account.Id).Select(t => t.Id).ToHashSet();
        Assert.Equal(4, ids.Count);
        Assert.Contains(bySource[CategorySource.Provider], ids);
        Assert.Contains(bySource[CategorySource.Mcc], ids);
        Assert.Contains(bySource[CategorySource.Rule], ids);
        Assert.Contains(bySource[CategorySource.User], ids);
    }

    // ---- TransactionRepository.GetByCategorySourcesAsync ----

    [Fact]
    public async Task GetByCategorySourcesAsync_MlAndAi_ReturnsOnlyThoseAndTracksThem()
    {
        // Arrange
        var account = TestData.Account();
        var byMl = TestData.Transaction(account.Id);
        byMl.AssignCategory(ReferenceData.CategoryIds.Groceries, CategorySource.ML);
        var byAi = TestData.Transaction(account.Id);
        byAi.AssignCategory(ReferenceData.CategoryIds.Groceries, CategorySource.AI);
        var byUser = TestData.Transaction(account.Id);
        byUser.SetUserCategory(ReferenceData.CategoryIds.Groceries);
        await using (var context = fixture.CreateContext())
        {
            context.Accounts.Add(account);
            context.Transactions.AddRange(byMl, byAi, byUser, TestData.Transaction(account.Id));
            await context.SaveChangesAsync();
        }

        // Act
        await using (var context = fixture.CreateContext())
        {
            var found = (await new TransactionRepository(context)
                    .GetByCategorySourcesAsync([CategorySource.ML, CategorySource.AI], CancellationToken.None))
                .Where(t => t.AccountId == account.Id)
                .ToList();

            // Assert: only the guesses, and a change on them is saved (the correction service relies on it).
            Assert.Equal(new[] { byMl.Id, byAi.Id }.Order(), found.Select(t => t.Id).Order());
            found.Single(t => t.Id == byMl.Id).AssignCategory(ReferenceData.CategoryIds.Housing, CategorySource.Rule);
            await context.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateContext();
        var saved = await readContext.Transactions.SingleAsync(t => t.Id == byMl.Id);
        Assert.Equal(CategorySource.Rule, saved.CategorySource);
    }
}
