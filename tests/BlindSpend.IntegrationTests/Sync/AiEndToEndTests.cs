using System.Globalization;
using BlindSpend.Application.Assistant;
using BlindSpend.Application.Categorisation;
using BlindSpend.Application.Privacy;
using BlindSpend.Application.Sync;
using BlindSpend.Domain.Categories;
using BlindSpend.Infrastructure.BankData.Fake;
using BlindSpend.Infrastructure.Persistence;
using BlindSpend.Infrastructure.Persistence.Repositories;
using BlindSpend.Infrastructure.Persistence.Seed;
using BlindSpend.IntegrationTests.Persistence;
using BlindSpend.IntegrationTests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BlindSpend.IntegrationTests.Sync;

// The AI features on a real PostgreSQL, with a scripted model instead of Ollama:
// what was sent to the model is checked against the data in the database.
[Collection(PostgresCollection.Name)]
public class AiEndToEndTests(PostgresFixture fixture)
{
    private static readonly DateOnly Today = new(2026, 11, 29);

    private readonly string _providerName = "Fake-" + TestData.UniqueId()[..8];
    private readonly ScriptedChatClient _chat = new();

    private PrivacyFilter Filter(AppDbContext context)
    {
        var time = FixedTimeProvider.On(Today);
        return new PrivacyFilter(
            _chat,
            new TransparencyLogger(new AiExchangeLogRepository(context), new UnitOfWork(context), time),
            time,
            NullLogger<PrivacyFilter>.Instance);
    }

    private async Task SyncAsync()
    {
        await using var context = fixture.CreateContext();
        var bank = new RenamedBankDataProvider(new FakeDataProvider(FixedTimeProvider.On(Today)), _providerName);
        await new SyncService(bank, new AccountRepository(context), new TransactionRepository(context), new UnitOfWork(context))
            .SyncAsync(Today.AddDays(-89), Today, CancellationToken.None);
    }

    [Fact]
    public async Task Categorisation_MerchantsNothingElseKnows_AreCategorisedByTheAiFromTheirNameOnly()
    {
        // Arrange
        await SyncAsync();
        _chat.DefaultAnswer = "Groceries";

        // Act
        await using (var context = fixture.CreateContext())
        {
            await new CategorisationService(
                    new TransactionRepository(context),
                    new CategorisationDataRepository(context),
                    new NeverPredictingClassifier(),
                    Filter(context),
                    new UnitOfWork(context))
                .CategoriseAsync(CancellationToken.None);
        }

        // Assert: market payments categorised by the AI...
        await using var readContext = fixture.CreateContext();
        var market = await readContext.Transactions
            .Where(t => t.Provider == _providerName && t.Merchant == "Marche Bio").ToListAsync();
        Assert.NotEmpty(market);
        Assert.All(market, t =>
        {
            Assert.Equal(ReferenceData.CategoryIds.Groceries, t.CategoryId);
            Assert.Equal(CategorySource.AI, t.CategorySource);
        });

        // ...the rent (no merchant name) never sent...
        var rent = await readContext.Transactions.FirstAsync(t => t.Provider == _providerName && t.RawLabel.Contains("LOYER"));
        Assert.Null(rent.CategorySource);

        // ...and the model never saw a label, an amount or a date of these transactions.
        var sent = string.Join("\n", _chat.AllTextReceived);
        Assert.Contains("Merchant: Marche Bio", sent);
        Assert.DoesNotContain("SQ *MARCHE BIO", sent);
        Assert.DoesNotContain("LOYER", sent);
        Assert.All(market, t => Assert.DoesNotContain(t.Amount.ToString("0.00", CultureInfo.InvariantCulture), sent));
    }

    [Fact]
    public async Task Assistant_SpendingQuestion_ModelGetsOnlyTheRoundedDatabaseTotal()
    {
        // Arrange
        await SyncAsync();
        await using (var context = fixture.CreateContext())
        {
            await new CategorisationService(
                    new TransactionRepository(context),
                    new CategorisationDataRepository(context),
                    new NeverPredictingClassifier(),
                    new NeverSuggestingAi(),
                    new UnitOfWork(context))
                .CategoriseAsync(CancellationToken.None);
        }

        _chat.RespondsWithFunctionCall(BudgetFunctions.GetSpending, new Dictionary<string, object?>
        {
            ["category"] = "Restaurants",
            ["period"] = "2026-11",
        });
        _chat.RespondsWith("About that much on restaurants.");

        // Act
        Guid resultLogId;
        await using (var context = fixture.CreateContext())
        {
            var data = new CategorisationDataRepository(context);
            var assistant = new AssistantService(Filter(context), new BudgetFunctions(data, new BudgetQueries(context)), data);
            var answer = await assistant.AskAsync("How much on restaurants in November?", CancellationToken.None);
            Assert.Equal("About that much on restaurants.", answer.Text);
            resultLogId = answer.TransparencyLogIds[^1];
        }

        // Assert: compute the exact total the way the database does, then check the model only saw it rounded.
        await using var readContext = fixture.CreateContext();
        var november = readContext.Transactions
            .Where(t => t.CategoryId == ReferenceData.CategoryIds.Restaurants && t.Amount < 0
                && t.BookingDate >= new DateOnly(2026, 11, 1) && t.BookingDate <= new DateOnly(2026, 11, 30));
        var exact = -await november.SumAsync(t => t.Amount);
        var count = await november.CountAsync();
        var expectedPayload = PrivacyFilter.ToModelPayload(new SpendingResult("Restaurants", "2026-11", exact, count, "EUR"));

        var sent = string.Join("\n", _chat.AllTextReceived);
        Assert.Contains(expectedPayload, sent);
        Assert.DoesNotContain(exact.ToString("0.00", CultureInfo.InvariantCulture), sent);

        // The transparency log holds exactly that payload.
        var log = await readContext.AiExchangeLogs.SingleAsync(l => l.Id == resultLogId);
        Assert.Equal(expectedPayload, log.PayloadSent);
    }
}
