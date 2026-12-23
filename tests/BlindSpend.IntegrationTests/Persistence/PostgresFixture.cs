using BlindSpend.Infrastructure.Identity;
using BlindSpend.Infrastructure.Persistence;
using BlindSpend.IntegrationTests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace BlindSpend.IntegrationTests.Persistence;

// Starts one throwaway PostgreSQL container (Docker) for all tests, and applies the migrations.
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    // Owner of the data in the tests that are not about several users.
    private Guid _defaultUserId;

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await using var context = CreateContextFor(null);
        await context.Database.MigrateAsync();

        _defaultUserId = await CreateUserAsync();
    }

    // A new context per unit of work, like in the application.
    public AppDbContext CreateContext() => CreateContextFor(_defaultUserId);

    // Null: nobody is signed in.
    public AppDbContext CreateContextFor(Guid? userId) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options, new TestUser(userId));

    public async Task<Guid> CreateUserAsync()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var user = new AppUser { UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email };

        await using var context = CreateContextFor(null);
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}
