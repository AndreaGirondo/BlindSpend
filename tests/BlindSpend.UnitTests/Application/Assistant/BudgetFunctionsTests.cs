using BlindSpend.Application.Assistant;
using BlindSpend.Application.Categorisation;
using BlindSpend.Application.Persistence;
using BlindSpend.Domain.Categories;
using Moq;

namespace BlindSpend.UnitTests.Application.Assistant;

public class BudgetFunctionsTests
{
    private static readonly Category Transport = new("Transport");
    private static readonly Category Fuel = new("Fuel", Transport.Id);
    private static readonly Category Restaurants = new("Restaurants");

    private readonly Mock<ICategorisationDataRepository> _categorisationData = new();
    private readonly Mock<IBudgetQueries> _queries = new();
    private AmountAggregate _spending = new(312.40m, 7, ["EUR"]);
    private AmountAggregate _net = new(1098.27m, 40, ["EUR"]);

    public BudgetFunctionsTests()
    {
        _categorisationData
            .Setup(r => r.LoadAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CategorisationData([Transport, Fuel, Restaurants], [], []));
        _queries
            .Setup(q => q.GetSpendingAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _spending);
        _queries
            .Setup(q => q.GetNetAmountAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _net);
    }

    private Task<BudgetResult> ExecuteAsync(string name, params (string Key, string? Value)[] arguments) =>
        new BudgetFunctions(_categorisationData.Object, _queries.Object).ExecuteAsync(
            new FunctionCall(name, arguments.ToDictionary(a => a.Key, a => a.Value)),
            CancellationToken.None);

    // ---- GetSpending ----

    [Fact]
    public async Task ExecuteAsync_GetSpendingKnownCategory_ReturnsExactTotalForThatMonth()
    {
        // Act
        var result = await ExecuteAsync(BudgetFunctions.GetSpending, ("category", "Restaurants"), ("period", "2026-11"));

        // Assert: exact here; PrivacyFilter rounds it before the AI sees it.
        Assert.Equal(new SpendingResult("Restaurants", "2026-11", 312.40m, 7, "EUR"), result);
        _queries.Verify(q => q.GetSpendingAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { Restaurants.Id })),
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task ExecuteAsync_GetSpendingParentCategory_IncludesSubCategories()
    {
        // Act
        await ExecuteAsync(BudgetFunctions.GetSpending, ("category", "transport"), ("period", "2026-11"));

        // Assert
        _queries.Verify(q => q.GetSpendingAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(Transport.Id) && ids.Contains(Fuel.Id)),
            It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task ExecuteAsync_February_UsesTheLastDayOfTheMonth()
    {
        // Act
        await ExecuteAsync(BudgetFunctions.GetSpending, ("category", "Restaurants"), ("period", "2026-02"));

        // Assert
        _queries.Verify(q => q.GetSpendingAsync(
            It.IsAny<IReadOnlyCollection<Guid>>(), new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task ExecuteAsync_GetSpendingUnknownCategory_ReturnsErrorWithoutQuerying()
    {
        // Act
        var result = await ExecuteAsync(BudgetFunctions.GetSpending, ("category", "Gambling"), ("period", "2026-11"));

        // Assert
        Assert.IsType<FunctionError>(result);
        _queries.Verify(q => q.GetSpendingAsync(
            It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("November")]
    [InlineData("2026-13")]
    [InlineData("2026-11-15")]
    public async Task ExecuteAsync_InvalidPeriod_ReturnsError(string? period)
    {
        // Act
        var result = await ExecuteAsync(BudgetFunctions.GetSpending, ("category", "Restaurants"), ("period", period));

        // Assert
        var error = Assert.IsType<FunctionError>(result);
        Assert.Contains("yyyy-MM", error.Message);
    }

    // ---- GetMonthlyMargin ----

    [Fact]
    public async Task ExecuteAsync_GetMonthlyMargin_ReturnsIncomeMinusExpenses()
    {
        // Act
        var result = await ExecuteAsync(BudgetFunctions.GetMonthlyMargin, ("period", "2026-11"));

        // Assert
        Assert.Equal(new MarginResult("2026-11", 1098.27m, "EUR"), result);
    }

    // ---- Unknown functions and declarations ----

    [Fact]
    public async Task ExecuteAsync_UnknownFunction_ReturnsError()
    {
        // Act: the model may only trigger the declared functions, never arbitrary code or SQL.
        var result = await ExecuteAsync("DeleteAllTransactions");

        // Assert
        Assert.IsType<FunctionError>(result);
    }

    [Fact]
    public void Declarations_Always_ExposeExactlyTheTwoBudgetFunctions()
    {
        // Act
        var names = BudgetFunctions.Declarations.Select(d => d.Name);

        // Assert
        Assert.Equal([BudgetFunctions.GetSpending, BudgetFunctions.GetMonthlyMargin], names);
    }

    // ---- Currencies ----

    [Fact]
    public async Task ExecuteAsync_SpendingInSeveralCurrencies_ReturnsErrorInsteadOfAMeaninglessSum()
    {
        // Arrange
        _spending = new AmountAggregate(130m, 4, ["CHF", "EUR"]);

        // Act
        var result = await ExecuteAsync(BudgetFunctions.GetSpending, ("category", "Restaurants"), ("period", "2026-11"));

        // Assert
        Assert.Contains("several currencies", Assert.IsType<FunctionError>(result).Message);
    }

    [Fact]
    public async Task ExecuteAsync_MarginInSeveralCurrencies_ReturnsError()
    {
        // Arrange
        _net = new AmountAggregate(800m, 30, ["CHF", "EUR"]);

        // Act
        var result = await ExecuteAsync(BudgetFunctions.GetMonthlyMargin, ("period", "2026-11"));

        // Assert
        Assert.IsType<FunctionError>(result);
    }

    [Fact]
    public async Task ExecuteAsync_NothingSpent_ReturnsZeroWithoutCurrency()
    {
        // Arrange
        _spending = new AmountAggregate(0m, 0, []);

        // Act
        var result = await ExecuteAsync(BudgetFunctions.GetSpending, ("category", "Restaurants"), ("period", "2026-11"));

        // Assert
        Assert.Equal(new SpendingResult("Restaurants", "2026-11", 0m, 0, null), result);
    }
}
