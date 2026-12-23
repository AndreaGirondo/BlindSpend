using BlindSpend.Application.BankData;
using BlindSpend.Application.Categorisation;
using BlindSpend.Application.Persistence;
using BlindSpend.Infrastructure.Ai;
using BlindSpend.Infrastructure.BankData.Fake;
using BlindSpend.Infrastructure.Categorisation;
using BlindSpend.Infrastructure.Persistence;
using BlindSpend.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OllamaSharp;

namespace BlindSpend.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "BlindSpend";

    // Registers every Infrastructure implementation. Called once from Program.cs.
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // The connection string is read when the DbContext is first used, not at startup:
        // the API still starts when no database is configured.
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is missing.")));

        // Scoped = one instance per request: all repositories share the same AppDbContext,
        // so a single IUnitOfWork.SaveChangesAsync commits everything atomically.
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<ITransactionRepository, TransactionRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ICategoryRuleRepository, CategoryRuleRepository>();
        services.AddScoped<ICategorisationDataRepository, CategorisationDataRepository>();
        services.AddScoped<IAiExchangeLogRepository, AiExchangeLogRepository>();
        services.AddScoped<IBudgetQueries, BudgetQueries>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Scoped, never shared: trained on each categorisation run with the current user's transactions only.
        services.AddScoped<ICategoryClassifier, MlCategoryClassifier>();

        AddChatClient(services, configuration);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IBankDataProvider, FakeDataProvider>();

        return services;
    }

    // Ollama locally (injected by Aspire); an Azure-hosted model later, by configuration only.
    // Only PrivacyFilter may use this client.
    private static void AddChatClient(IServiceCollection services, IConfiguration configuration)
    {
        var connection = ChatModelConnection.TryParse(configuration.GetConnectionString(ChatModelConnection.ConnectionStringName));

        if (connection is null)
        {
            services.AddSingleton<IChatClient, UnavailableChatClient>();
            return;
        }

        services.AddSingleton<IChatClient>(_ => new OllamaApiClient(connection.Endpoint, connection.Model));
    }

    // Development only: creates or updates the schema at startup. Skipped when no database
    // is configured, so "dotnet run" still works without Aspire or user-secrets.
    public static async Task MigrateDatabaseAsync(
        this IServiceProvider services, IConfiguration configuration, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString(ConnectionStringName)))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }
}
