using BlindSpend.Application.Persistence;
using BlindSpend.Domain.AiExchanges;
using BlindSpend.Domain.Categories;
using BlindSpend.Infrastructure.Persistence;
using BlindSpend.Infrastructure.Persistence.Repositories;
using BlindSpend.Infrastructure.Persistence.Seed;

namespace BlindSpend.IntegrationTests.Persistence;

[Collection(PostgresCollection.Name)]
public class AiPersistenceTests(PostgresFixture fixture)
{
    // ---- AiExchangeLogRepository ----

    [Fact]
    public async Task GetLatestAsync_SeveralLogs_ReturnsNewestFirstLimitedToCount()
    {
        // Arrange: far-future dates so these are the newest rows of the shared database.
        var marker = TestData.UniqueId();
        var oldest = new AiExchangeLog(marker, "Question", "{}", new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var middle = new AiExchangeLog(marker, "GetSpending", "{}", new DateTimeOffset(2099, 1, 2, 0, 0, 0, TimeSpan.Zero));
        var newest = new AiExchangeLog(marker, "GetSpending", "{}", new DateTimeOffset(2099, 1, 3, 0, 0, 0, TimeSpan.Zero));
        await using (var context = fixture.CreateContext())
        {
            var repository = new AiExchangeLogRepository(context);
            repository.Add(oldest);
            repository.Add(newest);
            repository.Add(middle);
            await new UnitOfWork(context).SaveChangesAsync(CancellationToken.None);
        }

        await using var readContext = fixture.CreateContext();

        // Act
        var latest = await new AiExchangeLogRepository(readContext).GetLatestAsync(2, CancellationToken.None);

        // Assert
        Assert.Equal([newest.Id, middle.Id], latest.Select(l => l.Id));
    }

    // ---- BudgetQueries: SUM computed by PostgreSQL ----

    [Fact]
    public async Task GetSpendingAsync_CategoryAndMonth_SumsOnlyExpensesOfThoseCategoriesInRange()
    {
        // Arrange: a dedicated category, so other tests' data never counts.
        var category = new Category("Spending-" + TestData.UniqueId()[..8]);
        var account = TestData.Account();
        var november = new DateOnly(2026, 11, 15);
        await using (var context = fixture.CreateContext())
        {
            context.Categories.Add(category);
            context.Accounts.Add(account);
            context.Transactions.AddRange(
                Categorised(account.Id, -42.80m, november, category.Id),
                Categorised(account.Id, -12.90m, new DateOnly(2026, 11, 1), category.Id),   // first day included
                Categorised(account.Id, -56.20m, new DateOnly(2026, 11, 30), category.Id),  // last day included
                Categorised(account.Id, -99.00m, new DateOnly(2026, 10, 31), category.Id),  // other month
                Categorised(account.Id, 20.00m, november, category.Id),                    // a refund is not spending
                Categorised(account.Id, -500.00m, november, ReferenceData.CategoryIds.Housing)); // other category
            await context.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateContext();

        // Act
        var spending = await new BudgetQueries(readContext).GetSpendingAsync(
            [category.Id], new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), CancellationToken.None);

        // Assert: exact and positive, with the number of transactions it covers and their currency.
        Assert.Equal(111.90m, spending.Total);
        Assert.Equal(3, spending.TransactionCount);
        Assert.Equal(["EUR"], spending.Currencies);
    }

    [Fact]
    public async Task GetNetAmountAsync_SeveralCurrencies_ListsEachCurrency()
    {
        // Arrange: a far-future month nobody else uses.
        var account = TestData.Account();
        var day = new DateOnly(2096, 7, 10);
        var inFrancs = new BlindSpend.Domain.Transactions.Transaction(
            account.Id, "Fake", TestData.UniqueId(), -20.00m, "CHF", day, null, "CB SBB 10/07", null, null, null,
            BlindSpend.Domain.Transactions.TransactionStatus.Booked);
        await using (var context = fixture.CreateContext())
        {
            context.Accounts.Add(account);
            context.Transactions.AddRange(
                TestData.Transaction(account.Id, amount: 100.00m, bookingDate: day),
                TestData.Transaction(account.Id, amount: -30.00m, bookingDate: day),
                inFrancs);
            await context.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateContext();

        // Act
        var net = await new BudgetQueries(readContext).GetNetAmountAsync(
            new DateOnly(2096, 7, 1), new DateOnly(2096, 7, 31), CancellationToken.None);

        // Assert: BudgetFunctions refuses to add euros and francs together.
        Assert.Equal(3, net.TransactionCount);
        Assert.Equal(["CHF", "EUR"], net.Currencies);
    }

    [Fact]
    public async Task GetSpendingByCategoryAsync_Month_GroupsExpensesPerCategory()
    {
        // Arrange: a far-future month nobody else uses, two dedicated categories.
        var food = new Category("Food-" + TestData.UniqueId()[..8]);
        var travel = new Category("Travel-" + TestData.UniqueId()[..8]);
        var account = TestData.Account();
        var day = new DateOnly(2098, 5, 10);
        await using (var context = fixture.CreateContext())
        {
            context.Categories.AddRange(food, travel);
            context.Accounts.Add(account);
            context.Transactions.AddRange(
                Categorised(account.Id, -10.00m, day, food.Id),
                Categorised(account.Id, -15.50m, day, food.Id),
                Categorised(account.Id, -200.00m, day, travel.Id),
                Categorised(account.Id, 50.00m, day, travel.Id),            // income ignored
                TestData.Transaction(account.Id, amount: -7.25m, bookingDate: day)); // uncategorised
            await context.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateContext();

        // Act
        var lines = await new BudgetQueries(readContext).GetSpendingByCategoryAsync(
            new DateOnly(2098, 5, 1), new DateOnly(2098, 5, 31), CancellationToken.None);

        // Assert: biggest first, uncategorised spending reported with a null category.
        Assert.Equal(
            [new(travel.Id, 200.00m), new(food.Id, 25.50m), new(null, 7.25m)],
            lines);
    }

    [Fact]
    public async Task GetByPeriodAsync_Month_ReturnsAllAccountsNewestFirst()
    {
        // Arrange
        var first = TestData.Account();
        var second = TestData.Account();
        await using (var context = fixture.CreateContext())
        {
            context.Accounts.AddRange(first, second);
            context.Transactions.AddRange(
                TestData.Transaction(first.Id, externalId: "early", bookingDate: new DateOnly(2097, 3, 2)),
                TestData.Transaction(second.Id, externalId: "late", bookingDate: new DateOnly(2097, 3, 28)),
                TestData.Transaction(first.Id, externalId: "outside", bookingDate: new DateOnly(2097, 4, 1)));
            await context.SaveChangesAsync();
        }

        await using var readContext = fixture.CreateContext();

        // Act
        var found = await new TransactionRepository(readContext).GetByPeriodAsync(
            new DateOnly(2097, 3, 1), new DateOnly(2097, 3, 31), CancellationToken.None);

        // Assert
        Assert.Equal(["late", "early"], found.Select(t => t.ExternalId));
    }

    [Fact]
    public async Task GetSpendingAsync_NothingSpent_ReturnsZero()
    {
        // Arrange
        await using var context = fixture.CreateContext();

        // Act
        var spending = await new BudgetQueries(context).GetSpendingAsync(
            [Guid.CreateVersion7()], new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), CancellationToken.None);

        // Assert
        Assert.Equal(new AmountAggregate(0m, 0, []), spending with { Currencies = [] });
        Assert.Empty(spending.Currencies);
    }

    private static BlindSpend.Domain.Transactions.Transaction Categorised(
        Guid accountId, decimal amount, DateOnly bookingDate, Guid categoryId)
    {
        var transaction = TestData.Transaction(accountId, amount: amount, bookingDate: bookingDate);
        transaction.AssignCategory(categoryId, CategorySource.Mcc);
        return transaction;
    }
}
