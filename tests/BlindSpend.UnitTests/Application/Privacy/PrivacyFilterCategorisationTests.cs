using BlindSpend.Application.Privacy;
using BlindSpend.Domain.Categories;
using static BlindSpend.UnitTests.Application.Categorisation.CategorisationTestData;

namespace BlindSpend.UnitTests.Application.Privacy;

// Categorisation level 5: the single documented exception, a merchant name alone.
public class PrivacyFilterCategorisationTests : PrivacyFilterTestBase
{
    private static readonly IReadOnlyList<Category> Categories = [Groceries, Restaurants, Housing];

    private Task<Guid?> SuggestAsync(string merchant = "Marche Bio", CancellationToken cancellationToken = default) =>
        CreateFilter().SuggestCategoryAsync(merchant, Categories, cancellationToken);

    // ---- What the model receives ----

    [Fact]
    public async Task SuggestCategoryAsync_Always_SendsOnlyTheMerchantNameAndCategoryNames()
    {
        // Arrange
        Chat.RespondsWith("Groceries");

        // Act
        await SuggestAsync();

        // Assert
        var request = Assert.Single(Chat.Requests);
        var userMessage = FakeTestText(request[^1]);
        Assert.Equal("Categories: Groceries, Restaurants, Housing\nMerchant: Marche Bio", userMessage);
    }

    [Fact]
    public async Task SuggestCategoryAsync_Always_LogsExactlyWhatIsSentBeforeSendingIt()
    {
        // Arrange
        Chat.RespondsWith("Groceries");

        // Act
        await SuggestAsync();

        // Assert
        Assert.Equal(["log", "send"], Events);
        var log = Assert.Single(Logs);
        var sent = string.Join("\n", Chat.Requests[0].Select(FakeTestText));
        Assert.Equal(sent, log.PayloadSent);
        Assert.Equal("SuggestCategory", log.FunctionCalled);
        Assert.DoesNotContain("Marche Bio", log.Question); // the question column stays generic
    }

    // ---- Reading the answer ----

    [Theory]
    [InlineData("Groceries")]
    [InlineData("groceries")]
    [InlineData("  \"Groceries\". ")]
    public async Task SuggestCategoryAsync_AnswerIsACategoryName_ReturnsItsId(string answer)
    {
        // Arrange
        Chat.RespondsWith(answer);

        // Act
        var categoryId = await SuggestAsync();

        // Assert
        Assert.Equal(Groceries.Id, categoryId);
    }

    [Theory]
    [InlineData("UNKNOWN")]
    [InlineData("Gambling")]                                  // a category the user does not have
    [InlineData("I think it is probably Groceries")]          // not just a name
    public async Task SuggestCategoryAsync_AnswerIsNotOneOfTheCategories_ReturnsNull(string answer)
    {
        // Arrange
        Chat.RespondsWith(answer);

        // Act
        var categoryId = await SuggestAsync();

        // Assert
        Assert.Null(categoryId);
    }

    // ---- Failures: the AI is only a last resort ----

    [Fact]
    public async Task SuggestCategoryAsync_ModelUnreachable_ReturnsNullWithoutThrowing()
    {
        // Arrange
        Chat.ExceptionToThrow = new HttpRequestException("Connection refused");

        // Act
        var categoryId = await SuggestAsync();

        // Assert
        Assert.Null(categoryId);
        Assert.Single(Logs); // the attempt is still on the record
    }

    [Fact]
    public async Task SuggestCategoryAsync_ModelUnreachable_LogsAWarningWithoutTheMerchant()
    {
        // Arrange
        Chat.ExceptionToThrow = new HttpRequestException("Connection refused");

        // Act
        await SuggestAsync("Marche Bio");

        // Assert: the failure is visible in the Aspire dashboard, the merchant is not.
        var entry = Assert.Single(AppLog.Entries);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, entry.Level);
        Assert.Contains("HttpRequestException", entry.Message);
        Assert.DoesNotContain("Marche", entry.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(entry.Exception);
    }

    [Fact]
    public async Task SuggestCategoryAsync_ModelNotConfigured_ReturnsNull()
    {
        // Arrange
        Chat.ExceptionToThrow = new AiUnavailableException("No AI model is configured.");

        // Act
        var categoryId = await SuggestAsync();

        // Assert
        Assert.Null(categoryId);
    }

    [Fact]
    public async Task SuggestCategoryAsync_Cancelled_Throws()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        Chat.RespondsWith("Groceries");

        // Act
        var act = () => SuggestAsync(cancellationToken: cts.Token);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
    }

    [Fact]
    public async Task SuggestCategoryAsync_NoCategories_SendsNothing()
    {
        // Act
        var categoryId = await CreateFilter().SuggestCategoryAsync("Marche Bio", [], CancellationToken.None);

        // Assert
        Assert.Null(categoryId);
        Assert.Empty(Chat.Requests);
        Assert.Empty(Logs);
    }

    private static string FakeTestText(Microsoft.Extensions.AI.ChatMessage message) =>
        TestDoubles.FakeChatClient.TextOf(message);
}
