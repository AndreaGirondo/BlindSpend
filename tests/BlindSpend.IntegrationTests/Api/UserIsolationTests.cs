using System.Net;
using System.Net.Http.Json;
using BlindSpend.Api.Contracts;
using BlindSpend.Infrastructure.Persistence.Seed;
using BlindSpend.IntegrationTests.Persistence;

namespace BlindSpend.IntegrationTests.Api;

// Two people using the application through HTTP, both connected to the same (fake) bank.
[Collection(PostgresCollection.Name)]
public class UserIsolationTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    // A full month, always inside the 90 imported days.
    private static readonly string LastMonth = $"{DateTime.UtcNow.AddMonths(-1):yyyy-MM}";

    [Fact]
    public async Task Sync_SecondUserWithTheSameBank_ImportsTheirOwnCopy()
    {
        using var alice = await SignUpAsync();
        using var bob = await SignUpAsync();

        var aliceSync = await SyncAsync(alice);
        var bobBefore = await TransactionsAsync(bob);
        var bobSync = await SyncAsync(bob);

        Assert.Empty(bobBefore);
        Assert.True(aliceSync.TransactionsAdded > 0);
        Assert.Equal(aliceSync.TransactionsAdded, bobSync.TransactionsAdded);
        Assert.Empty((await TransactionsAsync(alice)).Select(t => t.Id).Intersect((await TransactionsAsync(bob)).Select(t => t.Id)));
    }

    [Fact]
    public async Task Spending_AnotherUserHasData_StaysEmpty()
    {
        using var alice = await SignUpAsync();
        using var bob = await SignUpAsync();
        await SyncAsync(alice);

        var spending = await ReadAsync<SpendingResponse>(await bob.GetAsync($"/api/spending?month={LastMonth}"));

        Assert.Equal(0, spending.TotalSpent);
        Assert.Empty(spending.Lines);
    }

    [Fact]
    public async Task SetCategory_TransactionOfAnotherUser_Returns404AndChangesNothing()
    {
        using var alice = await SignUpAsync();
        using var bob = await SignUpAsync();
        await SyncAsync(alice);
        var target = (await TransactionsAsync(alice))[0];

        using var response = await bob.SendAsync(
            HttpMethod.Put,
            $"/api/transactions/{target.Id}/category",
            new SetCategoryRequest(ReferenceData.CategoryIds.Shopping));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(target, (await TransactionsAsync(alice)).Single(t => t.Id == target.Id));
    }

    [Fact]
    public async Task SetCategory_RuleLearntForOneUser_DoesNotAffectAnother()
    {
        using var alice = await SignUpAsync();
        using var bob = await SignUpAsync();
        await SyncAsync(alice);
        var uncategorised = (await TransactionsAsync(alice)).First(t => t.CategoryId is null);

        using var correction = await alice.SendAsync(
            HttpMethod.Put,
            $"/api/transactions/{uncategorised.Id}/category",
            new SetCategoryRequest(ReferenceData.CategoryIds.Shopping));
        await SyncAsync(bob);

        Assert.Equal(HttpStatusCode.OK, correction.StatusCode);
        var same = (await TransactionsAsync(bob)).Where(t => t.RawLabel == uncategorised.RawLabel).ToList();
        Assert.NotEmpty(same);
        Assert.All(same, t => Assert.Null(t.CategoryId));
    }

    private async Task<ApiSession> SignUpAsync()
    {
        var session = api.CreateSession();
        using var response = await session.PostAsync(
            "/api/auth/register", new CredentialsRequest($"{Guid.NewGuid():N}@example.com", "a long test passphrase"));
        response.EnsureSuccessStatusCode();
        return session;
    }

    private static async Task<SyncResponse> SyncAsync(ApiSession session) =>
        await ReadAsync<SyncResponse>(await session.PostAsync("/api/sync?days=90"));

    private static async Task<List<TransactionDto>> TransactionsAsync(ApiSession session) =>
        await ReadAsync<List<TransactionDto>>(await session.GetAsync($"/api/transactions?month={LastMonth}"));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }
}
