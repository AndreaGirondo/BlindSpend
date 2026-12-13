using BlindSpend.Domain.Categories;
using BlindSpend.Domain.Transactions;

namespace BlindSpend.UnitTests.Domain.Transactions;

public class TransactionTests
{
    private static readonly Guid ValidAccountId = Guid.CreateVersion7();
    private static readonly DateOnly ValidBookingDate = new(2026, 11, 28);

    // Valid by default: each test overrides only the value it checks.
    private static Transaction CreateTransaction(
        Guid? accountId = null,
        string provider = "Fake",
        string externalId = "ext-001",
        decimal amount = -42.50m,
        string currency = "EUR",
        DateOnly? bookingDate = null,
        DateOnly? valueDate = null,
        string rawLabel = "CB SUPERMARKET 28/11",
        string? merchant = "Supermarket",
        string? mcc = "5411",
        string? providerCategory = "Groceries",
        TransactionStatus status = TransactionStatus.Booked)
        => new(
            accountId ?? ValidAccountId,
            provider,
            externalId,
            amount,
            currency,
            bookingDate ?? ValidBookingDate,
            valueDate,
            rawLabel,
            merchant,
            mcc,
            providerCategory,
            status);

    // ---- Valid input ----

    [Fact]
    public void Constructor_ValidArguments_SetsAllProperties()
    {
        // Arrange
        var valueDate = new DateOnly(2026, 11, 29);

        // Act
        var transaction = CreateTransaction(valueDate: valueDate, status: TransactionStatus.Pending);

        // Assert
        Assert.Equal(ValidAccountId, transaction.AccountId);
        Assert.Equal("Fake", transaction.Provider);
        Assert.Equal("ext-001", transaction.ExternalId);
        Assert.Equal(-42.50m, transaction.Amount);
        Assert.Equal("EUR", transaction.Currency);
        Assert.Equal(ValidBookingDate, transaction.BookingDate);
        Assert.Equal(valueDate, transaction.ValueDate);
        Assert.Equal("CB SUPERMARKET 28/11", transaction.RawLabel);
        Assert.Equal("Supermarket", transaction.Merchant);
        Assert.Equal("5411", transaction.Mcc);
        Assert.Equal("Groceries", transaction.ProviderCategory);
        Assert.Equal(TransactionStatus.Pending, transaction.Status);
    }

    [Fact]
    public void Constructor_ValidArguments_GeneratesNonEmptyId()
    {
        // Act
        var transaction = CreateTransaction();

        // Assert
        Assert.NotEqual(Guid.Empty, transaction.Id);
    }

    [Fact]
    public void Constructor_CalledTwice_GeneratesDifferentIds()
    {
        // Act
        var first = CreateTransaction();
        var second = CreateTransaction();

        // Assert
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void Constructor_ValidArguments_LeavesTransactionUncategorised()
    {
        // Act
        var transaction = CreateTransaction();

        // Assert
        Assert.Null(transaction.CategoryId);
        Assert.Null(transaction.CategorySource);
    }

    [Theory]
    [InlineData(-42.50)]
    [InlineData(0)]
    [InlineData(1500.00)]
    public void Constructor_AnyAmount_KeepsAmountAndSign(decimal amount)
    {
        // Act
        var transaction = CreateTransaction(amount: amount);

        // Assert
        Assert.Equal(amount, transaction.Amount);
    }

    [Fact]
    public void Constructor_OptionalFieldsNull_IsAccepted()
    {
        // Act
        var transaction = CreateTransaction(valueDate: null, merchant: null, mcc: null, providerCategory: null);

        // Assert
        Assert.Null(transaction.ValueDate);
        Assert.Null(transaction.Merchant);
        Assert.Null(transaction.Mcc);
        Assert.Null(transaction.ProviderCategory);
    }

    [Theory]
    [InlineData("0000")]
    [InlineData("5411")]
    [InlineData("9999")]
    public void Constructor_ValidMcc_IsAccepted(string mcc)
    {
        // Act
        var transaction = CreateTransaction(mcc: mcc);

        // Assert
        Assert.Equal(mcc, transaction.Mcc);
    }

    [Theory]
    [InlineData(TransactionStatus.Pending)]
    [InlineData(TransactionStatus.Booked)]
    public void Constructor_DefinedStatus_IsAccepted(TransactionStatus status)
    {
        // Act
        var transaction = CreateTransaction(status: status);

        // Assert
        Assert.Equal(status, transaction.Status);
    }

    // ---- Invalid input ----

    [Fact]
    public void Constructor_EmptyAccountId_ThrowsArgumentException()
    {
        // Arrange
        var act = () => CreateTransaction(accountId: Guid.Empty);

        // Act
        var exception = Assert.Throws<ArgumentException>(act);

        // Assert
        Assert.Equal("accountId", exception.ParamName);
    }

    // null throws ArgumentNullException (a subclass of ArgumentException): ThrowsAny accepts both.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_BlankProvider_ThrowsArgumentException(string? provider)
    {
        // Arrange
        var act = () => CreateTransaction(provider: provider!);

        // Act
        var exception = Assert.ThrowsAny<ArgumentException>(act);

        // Assert
        Assert.Equal("provider", exception.ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_BlankExternalId_ThrowsArgumentException(string? externalId)
    {
        // Arrange
        var act = () => CreateTransaction(externalId: externalId!);

        // Act
        var exception = Assert.ThrowsAny<ArgumentException>(act);

        // Assert
        Assert.Equal("externalId", exception.ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_BlankRawLabel_ThrowsArgumentException(string? rawLabel)
    {
        // Arrange
        var act = () => CreateTransaction(rawLabel: rawLabel!);

        // Act
        var exception = Assert.ThrowsAny<ArgumentException>(act);

        // Assert
        Assert.Equal("rawLabel", exception.ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("eur")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("E1R")]
    [InlineData("ÉUR")]
    public void Constructor_InvalidCurrency_ThrowsArgumentException(string? currency)
    {
        // Arrange
        var act = () => CreateTransaction(currency: currency!);

        // Act
        var exception = Assert.Throws<ArgumentException>(act);

        // Assert
        Assert.Equal("currency", exception.ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12A4")]
    public void Constructor_InvalidMcc_ThrowsArgumentException(string mcc)
    {
        // Arrange
        var act = () => CreateTransaction(mcc: mcc);

        // Act
        var exception = Assert.Throws<ArgumentException>(act);

        // Assert
        Assert.Equal("mcc", exception.ParamName);
    }

    [Fact]
    public void Constructor_UndefinedStatus_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var act = () => CreateTransaction(status: (TransactionStatus)42);

        // Act
        var exception = Assert.Throws<ArgumentOutOfRangeException>(act);

        // Assert
        Assert.Equal("status", exception.ParamName);
    }

    // ---- Privacy: error messages never contain the received value ----

    [Theory]
    [InlineData("xyz")]
    [InlineData("QWERTY")]
    public void Constructor_InvalidCurrency_MessageDoesNotContainValue(string currency)
    {
        // Arrange
        var act = () => CreateTransaction(currency: currency);

        // Act
        var exception = Assert.Throws<ArgumentException>(act);

        // Assert
        Assert.DoesNotContain(currency, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Constructor_InvalidMcc_MessageDoesNotContainValue()
    {
        // Arrange
        const string mcc = "98X7";
        var act = () => CreateTransaction(mcc: mcc);

        // Act
        var exception = Assert.Throws<ArgumentException>(act);

        // Assert
        Assert.DoesNotContain(mcc, exception.Message);
    }

    // ---- AssignCategory ----

    [Theory]
    [InlineData(CategorySource.Provider)]
    [InlineData(CategorySource.Mcc)]
    [InlineData(CategorySource.Rule)]
    [InlineData(CategorySource.ML)]
    [InlineData(CategorySource.AI)]
    public void AssignCategory_Uncategorised_SetsCategoryAndReturnsTrue(CategorySource source)
    {
        // Arrange
        var transaction = CreateTransaction();
        var categoryId = Guid.CreateVersion7();

        // Act
        var assigned = transaction.AssignCategory(categoryId, source);

        // Assert
        Assert.True(assigned);
        Assert.Equal(categoryId, transaction.CategoryId);
        Assert.Equal(source, transaction.CategorySource);
    }

    [Fact]
    public void AssignCategory_AlreadyAutoCategorised_OverwritesAndReturnsTrue()
    {
        // Arrange
        var transaction = CreateTransaction();
        transaction.AssignCategory(Guid.CreateVersion7(), CategorySource.Mcc);
        var newCategoryId = Guid.CreateVersion7();

        // Act
        var assigned = transaction.AssignCategory(newCategoryId, CategorySource.ML);

        // Assert
        Assert.True(assigned);
        Assert.Equal(newCategoryId, transaction.CategoryId);
        Assert.Equal(CategorySource.ML, transaction.CategorySource);
    }

    [Fact]
    public void AssignCategory_UserCategory_DoesNotOverwriteAndReturnsFalse()
    {
        // Arrange
        var transaction = CreateTransaction();
        var userCategoryId = Guid.CreateVersion7();
        transaction.SetUserCategory(userCategoryId);

        // Act
        var assigned = transaction.AssignCategory(Guid.CreateVersion7(), CategorySource.AI);

        // Assert
        Assert.False(assigned);
        Assert.Equal(userCategoryId, transaction.CategoryId);
        Assert.Equal(CategorySource.User, transaction.CategorySource);
    }

    [Fact]
    public void AssignCategory_UserSource_ThrowsArgumentException()
    {
        // Arrange
        var transaction = CreateTransaction();
        Action act = () => transaction.AssignCategory(Guid.CreateVersion7(), CategorySource.User);

        // Act
        var exception = Assert.Throws<ArgumentException>(act);

        // Assert
        Assert.Equal("source", exception.ParamName);
        Assert.Null(transaction.CategorySource);
    }

    [Fact]
    public void AssignCategory_EmptyCategoryId_ThrowsArgumentException()
    {
        // Arrange
        var transaction = CreateTransaction();
        Action act = () => transaction.AssignCategory(Guid.Empty, CategorySource.Mcc);

        // Act
        var exception = Assert.Throws<ArgumentException>(act);

        // Assert
        Assert.Equal("categoryId", exception.ParamName);
        Assert.Null(transaction.CategoryId);
    }

    [Fact]
    public void AssignCategory_UndefinedSource_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var transaction = CreateTransaction();
        Action act = () => transaction.AssignCategory(Guid.CreateVersion7(), (CategorySource)42);

        // Act
        var exception = Assert.Throws<ArgumentOutOfRangeException>(act);

        // Assert
        Assert.Equal("source", exception.ParamName);
        Assert.Null(transaction.CategorySource);
    }

    // ---- SetUserCategory ----

    [Fact]
    public void SetUserCategory_Uncategorised_SetsUserCategory()
    {
        // Arrange
        var transaction = CreateTransaction();
        var categoryId = Guid.CreateVersion7();

        // Act
        transaction.SetUserCategory(categoryId);

        // Assert
        Assert.Equal(categoryId, transaction.CategoryId);
        Assert.Equal(CategorySource.User, transaction.CategorySource);
    }

    [Fact]
    public void SetUserCategory_AfterAutoCategory_OverwritesWithUserSource()
    {
        // Arrange
        var transaction = CreateTransaction();
        transaction.AssignCategory(Guid.CreateVersion7(), CategorySource.Rule);
        var userCategoryId = Guid.CreateVersion7();

        // Act
        transaction.SetUserCategory(userCategoryId);

        // Assert
        Assert.Equal(userCategoryId, transaction.CategoryId);
        Assert.Equal(CategorySource.User, transaction.CategorySource);
    }

    [Fact]
    public void SetUserCategory_AlreadyUserCategory_ReplacesCategory()
    {
        // Arrange
        var transaction = CreateTransaction();
        transaction.SetUserCategory(Guid.CreateVersion7());
        var newCategoryId = Guid.CreateVersion7();

        // Act
        transaction.SetUserCategory(newCategoryId);

        // Assert
        Assert.Equal(newCategoryId, transaction.CategoryId);
        Assert.Equal(CategorySource.User, transaction.CategorySource);
    }

    [Fact]
    public void SetUserCategory_EmptyCategoryId_ThrowsArgumentException()
    {
        // Arrange
        var transaction = CreateTransaction();
        var act = () => transaction.SetUserCategory(Guid.Empty);

        // Act
        var exception = Assert.Throws<ArgumentException>(act);

        // Assert
        Assert.Equal("categoryId", exception.ParamName);
        Assert.Null(transaction.CategoryId);
    }

    // ---- Book ----

    [Fact]
    public void Book_Pending_SetsBookedWithTheFinalAmountAndValueDate()
    {
        // Arrange: a 42.50 card payment, finally booked at 46.75 (tip added).
        var transaction = CreateTransaction(amount: -42.50m, valueDate: null, status: TransactionStatus.Pending);
        var valueDate = new DateOnly(2026, 11, 30);

        // Act
        transaction.Book(-46.75m, valueDate);

        // Assert
        Assert.Equal(TransactionStatus.Booked, transaction.Status);
        Assert.Equal(-46.75m, transaction.Amount);
        Assert.Equal(valueDate, transaction.ValueDate);
    }

    [Fact]
    public void Book_PendingWithoutValueDateFromBank_KeepsValueDateEmpty()
    {
        // Arrange
        var transaction = CreateTransaction(valueDate: null, status: TransactionStatus.Pending);

        // Act
        transaction.Book(-42.50m, valueDate: null);

        // Assert
        Assert.Equal(TransactionStatus.Booked, transaction.Status);
        Assert.Null(transaction.ValueDate);
    }

    [Fact]
    public void Book_AlreadyBooked_ChangesNothing()
    {
        // Arrange: a booked transaction is final.
        var valueDate = new DateOnly(2026, 11, 29);
        var transaction = CreateTransaction(amount: -42.50m, valueDate: valueDate, status: TransactionStatus.Booked);

        // Act
        transaction.Book(-99.99m, new DateOnly(2026, 12, 15));

        // Assert
        Assert.Equal(TransactionStatus.Booked, transaction.Status);
        Assert.Equal(-42.50m, transaction.Amount);
        Assert.Equal(valueDate, transaction.ValueDate);
    }

    [Fact]
    public void Book_Pending_KeepsItsCategory()
    {
        // Arrange
        var transaction = CreateTransaction(status: TransactionStatus.Pending);
        var categoryId = Guid.CreateVersion7();
        transaction.SetUserCategory(categoryId);

        // Act
        transaction.Book(-46.75m, new DateOnly(2026, 11, 30));

        // Assert
        Assert.Equal(categoryId, transaction.CategoryId);
        Assert.Equal(CategorySource.User, transaction.CategorySource);
    }
}
