using BlindSpend.Domain.AiExchanges;
using BlindSpend.Domain.Categories;
using BlindSpend.Infrastructure.Persistence;
using BlindSpend.Infrastructure.Persistence.Seed;
using BlindSpend.IntegrationTests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BlindSpend.IntegrationTests.Persistence;

// One user never reads another user's data, whatever the query.
[Collection(PostgresCollection.Name)]
public class DataOwnershipTests(PostgresFixture fixture)
{
    // Same content for everyone, on purpose. Anything else in the model must be filtered by user.
    private static readonly Type[] SharedEntities = [typeof(Category), typeof(MccMapping)];

    [Fact]
    public void Model_EveryEntity_IsFilteredByUserOrExplicitlyShared()
    {
        // Arrange
        using var context = fixture.CreateContext();

        // Act
        var unfiltered = context.Model.GetEntityTypes()
            .Where(e => e.GetDeclaredQueryFilters().Count == 0)
            .Select(e => e.ClrType)
            .Where(t => !IsIdentityType(t));

        // Assert: a new entity must be filtered, or added to SharedEntities knowingly.
        Assert.Equal(SharedEntities.OrderBy(t => t.Name), unfiltered.OrderBy(t => t.Name));
    }

    [Fact]
    public async Task Queries_OtherUser_SeeNoneOfTheOwnersData()
    {
        // Arrange
        var owner = await fixture.CreateUserAsync();
        await SavePersonalDataAsync(owner);
        var other = await fixture.CreateUserAsync();

        // Act and assert
        Assert.Equal((1, 1, 1, 1), await CountAsync(owner));
        Assert.Equal((0, 0, 0, 0), await CountAsync(other));
    }

    [Fact]
    public async Task Queries_NobodySignedIn_SeeNothing()
    {
        // Arrange
        await SavePersonalDataAsync(await fixture.CreateUserAsync());

        // Act and assert
        Assert.Equal((0, 0, 0, 0), await CountAsync(null));
    }

    [Fact]
    public async Task SaveChanges_NobodySignedIn_Throws()
    {
        // Arrange
        await using var context = fixture.CreateContextFor(null);
        context.Accounts.Add(TestData.Account());

        // Act
        var act = () => context.SaveChangesAsync();

        // Assert: better an error than data without an owner.
        await Assert.ThrowsAsync<InvalidOperationException>(act);
    }

    [Fact]
    public async Task SaveChanges_TwoUsersWithTheSameBankAndRule_BothSucceed()
    {
        // Arrange
        var first = await fixture.CreateUserAsync();
        var second = await fixture.CreateUserAsync();

        // Act: same external ids and same pattern for both.
        await SavePersonalDataAsync(first, "same-id");
        await SavePersonalDataAsync(second, "same-id");

        // Assert
        Assert.Equal((1, 1, 1, 1), await CountAsync(first));
        Assert.Equal((1, 1, 1, 1), await CountAsync(second));
    }

    [Fact]
    public async Task DeleteUser_WithData_DeletesTheirDataOnly()
    {
        // Arrange
        var deleted = await fixture.CreateUserAsync();
        var kept = await fixture.CreateUserAsync();
        await SavePersonalDataAsync(deleted);
        await SavePersonalDataAsync(kept);

        // Act
        await using (var context = fixture.CreateContextFor(null))
        {
            await context.Users.Where(u => u.Id == deleted).ExecuteDeleteAsync();
        }

        // Assert: filters ignored, so the rows are really gone and not just hidden.
        await using var readContext = fixture.CreateContextFor(null);
        Assert.False(await readContext.Accounts.IgnoreQueryFilters()
            .AnyAsync(a => EF.Property<Guid>(a, AppDbContext.OwnerId) == deleted));
        Assert.Equal((1, 1, 1, 1), await CountAsync(kept));
    }

    [Fact]
    public async Task Migration_DatabaseWithDataWithoutOwner_KeepsUsersAndDeletesTheRest()
    {
        // Arrange: a separate database, stopped just before the owner was introduced.
        var name = "upgrade_" + TestData.UniqueId()[..8];
        await using (var admin = fixture.CreateContext())
        {
#pragma warning disable EF1002 // generated name, not user input
            await admin.Database.ExecuteSqlRawAsync($"CREATE DATABASE {name}");
#pragma warning restore EF1002
        }

        var connection = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = name }.ConnectionString;
        await using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options, new TestUser(null));
        await context.GetService<IMigrator>().MigrateAsync("AddIdentity");
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "AspNetUsers" ("Id", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
            VALUES (gen_random_uuid(), false, false, false, true, 0);
            INSERT INTO "Accounts" ("Id", "Provider", "ExternalId", "Name", "IbanMasked", "Currency")
            VALUES (gen_random_uuid(), 'Fake', 'old', 'Old account', 'FR76 •••• 1234', 'EUR');
            """);

        // Act
        await context.Database.MigrateAsync();

        // Assert
        Assert.Equal(1, await context.Users.CountAsync());
        Assert.Equal(0, await context.Accounts.IgnoreQueryFilters().CountAsync());
    }

    private static bool IsIdentityType(Type type) =>
        type.Namespace is "Microsoft.AspNetCore.Identity" or "BlindSpend.Infrastructure.Identity";

    private async Task SavePersonalDataAsync(Guid userId, string? externalId = null)
    {
        var account = TestData.Account(externalId: externalId);
        await using var context = fixture.CreateContextFor(userId);
        context.Accounts.Add(account);
        context.Transactions.Add(TestData.Transaction(account.Id, externalId: externalId));
        context.CategoryRules.Add(new CategoryRule("SAME PATTERN", ReferenceData.CategoryIds.Shopping));
        context.AiExchangeLogs.Add(new AiExchangeLog("question", "None", "", DateTimeOffset.UtcNow));
        await context.SaveChangesAsync();
    }

    private async Task<(int Accounts, int Transactions, int Rules, int Logs)> CountAsync(Guid? userId)
    {
        await using var context = fixture.CreateContextFor(userId);
        return (
            await context.Accounts.CountAsync(),
            await context.Transactions.CountAsync(),
            await context.CategoryRules.CountAsync(),
            await context.AiExchangeLogs.CountAsync());
    }
}
