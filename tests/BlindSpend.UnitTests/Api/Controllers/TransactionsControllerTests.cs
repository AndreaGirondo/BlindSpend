using BlindSpend.Api.Contracts;
using BlindSpend.Api.Controllers;
using BlindSpend.Application.Categorisation;
using BlindSpend.Application.Persistence;
using BlindSpend.Domain.Categories;
using BlindSpend.Domain.Transactions;
using BlindSpend.UnitTests.Application.Categorisation;
using BlindSpend.UnitTests.TestDoubles;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace BlindSpend.UnitTests.Api.Controllers;

public class TransactionsControllerTests
{
    private readonly List<Transaction> _transactions = [];

    // The services are concrete classes: the controller is tested with the real ones over mocked repositories.
    private TransactionsController CreateController()
    {
        var transactions = new Mock<ITransactionRepository>();
        transactions
            .Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => _transactions.FirstOrDefault(t => t.Id == id));
        transactions
            .Setup(r => r.GetUncategorisedAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        transactions
            .Setup(r => r.GetByCategorySourcesAsync(It.IsAny<IReadOnlyCollection<CategorySource>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        transactions
            .Setup(r => r.GetByPeriodAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DateOnly from, DateOnly to, CancellationToken _) =>
                _transactions.Where(t => t.BookingDate >= from && t.BookingDate <= to).ToList());
        _periodQuery = transactions;

        var categories = new Mock<ICategoryRepository>();
        categories
            .Setup(r => r.ExistsAsync(CategorisationTestData.Groceries.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var categorisationData = new Mock<ICategorisationDataRepository>();
        categorisationData
            .Setup(r => r.LoadAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(CategorisationTestData.Data());

        var unitOfWork = new Mock<IUnitOfWork>();
        var correction = new CategoryCorrectionService(
            transactions.Object,
            categories.Object,
            new Mock<ICategoryRuleRepository>().Object,
            categorisationData.Object,
            unitOfWork.Object,
            new CategorisationService(transactions.Object, categorisationData.Object, new Mock<ICategoryClassifier>().Object, new Mock<IAiCategorySuggester>().Object, unitOfWork.Object));

        return new TransactionsController(
            correction, transactions.Object, categorisationData.Object, new FixedTimeProvider(Now));
    }

    private static readonly DateTimeOffset Now = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);
    private Mock<ITransactionRepository>? _periodQuery;

    // ---- GET /api/transactions ----

    [Fact]
    public async Task GetByMonth_NoMonth_ReturnsTheCurrentMonthWithCategoryNames()
    {
        // Arrange: the shared builder books on 2026-11-20, inside the "current" month.
        var transaction = CategorisationTestData.Transaction("CB SQ *MARCHE BIO 20/11", merchant: "Marche Bio");
        transaction.AssignCategory(CategorisationTestData.Groceries.Id, CategorySource.AI);
        _transactions.Add(transaction);
        var controller = CreateController();

        // Act
        var response = await controller.GetByMonth(month: null, CancellationToken.None);

        // Assert
        var ok = Assert.IsType<OkObjectResult>(response.Result);
        var dto = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<TransactionDto>>(ok.Value));
        Assert.Equal(transaction.Id, dto.Id);
        Assert.Equal("Groceries", dto.CategoryName);
        Assert.Equal("AI", dto.CategorySource);
        Assert.Equal("Booked", dto.Status);
        _periodQuery!.Verify(r => r.GetByPeriodAsync(
            new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task GetByMonth_GivenMonth_QueriesThatMonth()
    {
        // Arrange
        var controller = CreateController();

        // Act
        await controller.GetByMonth("2026-02", CancellationToken.None);

        // Assert
        _periodQuery!.Verify(r => r.GetByPeriodAsync(
            new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), It.IsAny<CancellationToken>()));
    }

    [Theory]
    [InlineData("November")]
    [InlineData("2026-13")]
    public async Task GetByMonth_InvalidMonth_ReturnsBadRequestOnMonth(string month)
    {
        // Arrange
        var controller = CreateController();

        // Act
        var response = await controller.GetByMonth(month, CancellationToken.None);

        // Assert
        var badRequest = Assert.IsType<BadRequestObjectResult>(response.Result);
        Assert.Contains("month", Assert.IsType<ValidationProblemDetails>(badRequest.Value).Errors.Keys);
    }

    [Fact]
    public async Task GetByMonth_Uncategorised_HasNoCategoryNameOrSource()
    {
        // Arrange
        _transactions.Add(CategorisationTestData.Transaction());
        var controller = CreateController();

        // Act
        var response = await controller.GetByMonth("2026-11", CancellationToken.None);

        // Assert
        var dto = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<TransactionDto>>(Assert.IsType<OkObjectResult>(response.Result).Value));
        Assert.Null(dto.CategoryId);
        Assert.Null(dto.CategoryName);
        Assert.Null(dto.CategorySource);
    }

    // ---- PUT /api/transactions/{id}/category ----

    [Fact]
    public async Task SetCategory_ValidCorrection_ReturnsOkWithRuleCreated()
    {
        // Arrange
        var transaction = CategorisationTestData.Transaction("CB SQ *MARCHE BIO 20/11");
        _transactions.Add(transaction);
        var controller = CreateController();

        // Act
        var response = await controller.SetCategory(
            transaction.Id, new SetCategoryRequest(CategorisationTestData.Groceries.Id), CancellationToken.None);

        // Assert
        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Equal(new SetCategoryResponse(RuleCreated: true, OtherTransactionsCategorised: 0), ok.Value);
        Assert.Equal(CategorySource.User, transaction.CategorySource);
    }

    [Fact]
    public async Task SetCategory_UnknownTransaction_ReturnsNotFound()
    {
        // Arrange
        var controller = CreateController();

        // Act
        var response = await controller.SetCategory(
            Guid.CreateVersion7(), new SetCategoryRequest(CategorisationTestData.Groceries.Id), CancellationToken.None);

        // Assert
        Assert.IsType<NotFoundResult>(response.Result);
    }

    [Fact]
    public async Task SetCategory_UnknownCategory_ReturnsBadRequestOnCategoryId()
    {
        // Arrange
        var transaction = CategorisationTestData.Transaction();
        _transactions.Add(transaction);
        var controller = CreateController();

        // Act
        var response = await controller.SetCategory(
            transaction.Id, new SetCategoryRequest(Guid.CreateVersion7()), CancellationToken.None);

        // Assert
        var badRequest = Assert.IsType<BadRequestObjectResult>(response.Result);
        var problem = Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        Assert.Contains(nameof(SetCategoryRequest.CategoryId), problem.Errors.Keys);
        Assert.Null(transaction.CategorySource);
    }
}
