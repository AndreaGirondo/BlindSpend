using System.Text.Json;
using BlindSpend.Application.Assistant;
using BlindSpend.Application.Privacy;
using Microsoft.Extensions.AI;

namespace BlindSpend.UnitTests.Application.Privacy;

// The assistant flow: question -> function call -> rounded result -> answer. Every privacy rule is checked
// against what the scripted model actually received.
public class PrivacyFilterAssistantTests : PrivacyFilterTestBase
{
    private const string Question = "How much did I spend on restaurants this month?";

    private static readonly Dictionary<string, object?> RestaurantsArgs = new()
    {
        ["category"] = "Restaurants",
        ["period"] = "2026-11",
    };

    private readonly List<FunctionCall> _executed = [];

    // The exact result the database would compute: 312.40 must never reach the model.
    private Func<FunctionCall, CancellationToken, Task<BudgetResult>> Execute(BudgetResult result) =>
        (call, _) =>
        {
            _executed.Add(call);
            return Task.FromResult(result);
        };

    private Task<AssistantAnswer> AnswerAsync(BudgetResult? result = null) =>
        CreateFilter().AnswerAsync(
            Question,
            ["Groceries", "Restaurants"],
            BudgetFunctions.Declarations,
            Execute(result ?? new SpendingResult("Restaurants", "2026-11", 312.40m, 7, "EUR")),
            CancellationToken.None);

    // ---- What the model receives ----

    [Fact]
    public async Task AnswerAsync_FirstSend_ContainsOnlyInstructionsQuestionAndCategoryNames()
    {
        // Arrange
        Chat.RespondsWith("I cannot answer that.");

        // Act
        await AnswerAsync();

        // Assert: two messages, no transaction anywhere.
        var first = Chat.Requests[0];
        Assert.Equal([ChatRole.System, ChatRole.User], first.Select(m => m.Role));
        Assert.Equal(Question, first[1].Text);
        Assert.Contains("Groceries, Restaurants", first[0].Text);
    }

    [Fact]
    public async Task AnswerAsync_Always_DeclaresTheBudgetFunctionsAsTools()
    {
        // Arrange
        Chat.RespondsWith("I cannot answer that.");

        // Act
        await AnswerAsync();

        // Assert
        var tools = Chat.Options[0]!.Tools!.Select(t => t.Name);
        Assert.Equal([BudgetFunctions.GetSpending, BudgetFunctions.GetMonthlyMargin], tools);
    }

    [Fact]
    public async Task AnswerAsync_FunctionCalled_ModelGetsTheRoundedTotalNeverTheExactOne()
    {
        // Arrange
        Chat.RespondsWithFunctionCall(BudgetFunctions.GetSpending, RestaurantsArgs).RespondsWith("About 310 €.");

        // Act
        await AnswerAsync();

        // Assert
        var everything = string.Join("\n", Chat.AllTextReceived);
        Assert.DoesNotContain("312.4", everything);
        Assert.DoesNotContain("312,4", everything);
        Assert.Contains("\"totalSpent\":310", everything);
    }

    [Fact]
    public async Task AnswerAsync_FunctionCalled_ExecutesItWithTheModelsArguments()
    {
        // Arrange
        Chat.RespondsWithFunctionCall(BudgetFunctions.GetSpending, RestaurantsArgs).RespondsWith("About 310 €.");

        // Act
        await AnswerAsync();

        // Assert
        var call = Assert.Single(_executed);
        Assert.Equal(BudgetFunctions.GetSpending, call.Name);
        Assert.Equal("Restaurants", call.Argument("category"));
        Assert.Equal("2026-11", call.Argument("period"));
    }

    [Fact]
    public async Task AnswerAsync_ArgumentsAsJson_AreReadAsText()
    {
        // Arrange: real models send JSON values, not .NET strings.
        var jsonArgs = new Dictionary<string, object?>
        {
            ["category"] = JsonDocument.Parse("\"Restaurants\"").RootElement,
            ["period"] = JsonDocument.Parse("\"2026-11\"").RootElement,
        };
        Chat.RespondsWithFunctionCall(BudgetFunctions.GetSpending, jsonArgs).RespondsWith("About 310 €.");

        // Act
        await AnswerAsync();

        // Assert
        Assert.Equal("Restaurants", Assert.Single(_executed).Argument("category"));
    }

    // ---- Transparency log ----

    [Fact]
    public async Task AnswerAsync_Always_LogsEverySendBeforeItHappens()
    {
        // Arrange
        Chat.RespondsWithFunctionCall(BudgetFunctions.GetSpending, RestaurantsArgs).RespondsWith("About 310 €.");

        // Act
        var answer = await AnswerAsync();

        // Assert: question logged, then sent; result logged, then sent.
        Assert.Equal(["log", "send", "log", "send"], Events);
        Assert.Equal(2, Logs.Count);
        Assert.Equal(Logs.Select(l => l.Id), answer.TransparencyLogIds);
    }

    [Fact]
    public async Task AnswerAsync_FunctionResult_LogsExactlyThePayloadTheModelReceived()
    {
        // Arrange
        Chat.RespondsWithFunctionCall(BudgetFunctions.GetSpending, RestaurantsArgs).RespondsWith("About 310 €.");

        // Act
        await AnswerAsync();

        // Assert
        var resultLog = Logs[1];
        Assert.Equal(BudgetFunctions.GetSpending, resultLog.FunctionCalled);
        Assert.Equal(Question, resultLog.Question);
        Assert.Contains(resultLog.PayloadSent, Chat.AllTextReceived);
    }

    // ---- Answer and limits ----

    [Fact]
    public async Task AnswerAsync_ModelAnswers_ReturnsItsText()
    {
        // Arrange
        Chat.RespondsWithFunctionCall(BudgetFunctions.GetSpending, RestaurantsArgs).RespondsWith("  About 310 € on restaurants.  ");

        // Act
        var answer = await AnswerAsync();

        // Assert
        Assert.Equal("About 310 € on restaurants.", answer.Text);
    }

    [Fact]
    public async Task AnswerAsync_ModelKeepsCallingFunctions_StopsAfterMaxRounds()
    {
        // Arrange
        for (var i = 0; i < PrivacyFilter.MaxRounds + 2; i++)
        {
            Chat.RespondsWithFunctionCall(BudgetFunctions.GetSpending, RestaurantsArgs, $"call-{i}");
        }

        // Act
        var answer = await AnswerAsync();

        // Assert
        Assert.Equal(PrivacyFilter.MaxRounds, Chat.Requests.Count);
        Assert.Contains("could not answer", answer.Text);
    }

    [Fact]
    public async Task AnswerAsync_ModelUnreachable_ThrowsAiUnavailableAfterLoggingTheQuestion()
    {
        // Arrange
        Chat.ExceptionToThrow = new HttpRequestException("Connection refused");

        // Act
        var act = () => AnswerAsync();

        // Assert
        await Assert.ThrowsAsync<AiUnavailableException>(act);
        Assert.Single(Logs);
    }

    // ---- ToModelPayload: the single place where a result becomes text for the model ----

    [Fact]
    public void ToModelPayload_SpendingResult_IsRoundedAndMarkedAsRounded()
    {
        // Act
        var payload = PrivacyFilter.ToModelPayload(new SpendingResult("Restaurants", "2026-11", 312.40m, 7, "EUR"));

        // Assert
        Assert.Equal("""{"category":"Restaurants","period":"2026-11","totalSpent":310,"currency":"EUR","rounded":true}""", payload);
    }

    [Fact]
    public void ToModelPayload_MarginResult_IsRounded()
    {
        // Act
        var payload = PrivacyFilter.ToModelPayload(new MarginResult("2026-11", 1098.27m, "EUR"));

        // Assert
        Assert.Equal("""{"period":"2026-11","remainingAfterExpenses":1100,"currency":"EUR","rounded":true}""", payload);
    }

    [Fact]
    public void ToModelPayload_FunctionError_ContainsOnlyTheMessage()
    {
        // Act
        var payload = PrivacyFilter.ToModelPayload(new FunctionError("Unknown category."));

        // Assert
        Assert.Equal("""{"error":"Unknown category."}""", payload);
    }

    // ---- Few transactions: a "total" would reveal them, only an upper bound is sent ----

    [Theory]
    [InlineData(1, "34.51", 50)]
    [InlineData(2, "112.48", 250)]
    public void ToModelPayload_FewerThanThreeTransactions_SendsOnlyAnUpperBound(int count, string totalText, int upperBound)
    {
        // Arrange
        var total = decimal.Parse(totalText, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var payload = PrivacyFilter.ToModelPayload(new SpendingResult("Restaurants", "2026-12", total, count, "EUR"));

        // Assert: no rounded total that would be one restaurant bill in disguise.
        Assert.Equal(
            $$"""{"category":"Restaurants","period":"2026-12","spentLessThan":{{upperBound}},"currency":"EUR","rounded":true}""",
            payload);
        Assert.DoesNotContain("totalSpent\"", payload);
    }

    [Fact]
    public void ToModelPayload_ThreeTransactions_SendsTheRoundedTotal()
    {
        // Act
        var payload = PrivacyFilter.ToModelPayload(new SpendingResult("Restaurants", "2026-12", 104.20m, 3, "EUR"));

        // Assert
        Assert.Contains("\"totalSpent\":100", payload);
    }

    [Fact]
    public void ToModelPayload_NoTransactions_SendsZero()
    {
        // Act
        var payload = PrivacyFilter.ToModelPayload(new SpendingResult("Restaurants", "2026-12", 0m, 0, null));

        // Assert
        Assert.Equal("""{"category":"Restaurants","period":"2026-12","totalSpent":0,"currency":null,"rounded":true}""", payload);
    }

    [Fact]
    public async Task AnswerAsync_Always_TellsTheModelToUseTheGivenCurrency()
    {
        // Arrange
        Chat.RespondsWith("About 310 EUR.");

        // Act
        await AnswerAsync();

        // Assert: the model once answered "dollars" when the currency was missing.
        Assert.Contains("ISO 4217 currency code", Chat.Requests[0][0].Text);
        Assert.Contains("spentLessThan", Chat.Requests[0][0].Text);
    }

    // ---- Application logs: warnings, never user data ----

    [Fact]
    public async Task AnswerAsync_ModelUnreachable_LogsAWarningWithoutTheQuestion()
    {
        // Arrange
        Chat.ExceptionToThrow = new HttpRequestException("Connection refused");

        // Act
        await Assert.ThrowsAsync<AiUnavailableException>(() => AnswerAsync());

        // Assert
        var entry = Assert.Single(AppLog.Entries);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, entry.Level);
        Assert.Contains("HttpRequestException", entry.Message);
        Assert.DoesNotContain("restaurants", entry.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(entry.Exception); // an exception message could echo what was sent
    }

    [Fact]
    public async Task AnswerAsync_TooManyRounds_LogsAWarning()
    {
        // Arrange
        for (var i = 0; i < PrivacyFilter.MaxRounds; i++)
        {
            Chat.RespondsWithFunctionCall(BudgetFunctions.GetSpending, RestaurantsArgs, $"call-{i}");
        }

        // Act
        await AnswerAsync();

        // Assert
        Assert.Contains(AppLog.Entries, e => e.Message.Contains("rounds of function calls", StringComparison.Ordinal));
    }
}
