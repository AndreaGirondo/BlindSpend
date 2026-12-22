using BlindSpend.Api;
using BlindSpend.Infrastructure;
using BlindSpend.IntegrationTests.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BlindSpend.IntegrationTests.Api;

// Runs the real API on a free local port, connected to the test database.
public sealed class ApiFixture(PostgresFixture postgres) : IAsyncLifetime
{
    private WebApplication? _app;

    private WebApplication App => _app ?? throw new InvalidOperationException("The API is not started.");

    // Every route the API exposes, to check that none is left unprotected.
    public IReadOnlyList<RouteEndpoint> Endpoints =>
        [.. App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];

    public async Task InitializeAsync()
    {
        // applicationName: controllers are looked up in the API assembly, not in the test runner.
        _app = ApiApplication.Build(
            ["--applicationName=BlindSpend.Api", "--environment=Testing"],
            builder =>
            {
                builder.WebHost.UseUrls("http://127.0.0.1:0");
                builder.Logging.ClearProviders();
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{DependencyInjection.ConnectionStringName}"] = postgres.ConnectionString,
                });
            });

        await _app.StartAsync();
    }

    public ApiSession CreateSession() => new(new Uri(App.Urls.First()));

    public async Task DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
