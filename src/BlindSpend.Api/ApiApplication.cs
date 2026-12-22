using BlindSpend.Api.Security;
using BlindSpend.Application.Assistant;
using BlindSpend.Application.Categorisation;
using BlindSpend.Application.Privacy;
using BlindSpend.Application.Sync;
using BlindSpend.Infrastructure;

namespace BlindSpend.Api;

// Builds the whole API: services, then HTTP pipeline. Program.cs runs it, and the integration tests
// start the same application on a free port (only the configuration changes).
public static class ApiApplication
{
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);

        // OpenTelemetry, health checks, service discovery and resilience (BlindSpend.ServiceDefaults).
        builder.AddServiceDefaults();

        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddCookieAuthentication();

        // Use cases (Application layer).
        builder.Services.AddScoped<SyncService>();
        builder.Services.AddScoped<CategorisationService>();
        builder.Services.AddScoped<CategoryCorrectionService>();
        builder.Services.AddScoped<BudgetFunctions>();
        builder.Services.AddScoped<AssistantService>();

        // Privacy: PrivacyFilter is the only gateway to the AI model; it logs every send.
        builder.Services.AddScoped<TransparencyLogger>();
        builder.Services.AddScoped<PrivacyFilter>();
        builder.Services.AddScoped<IAiCategorySuggester>(sp => sp.GetRequiredService<PrivacyFilter>());

        builder.Services.AddControllers();
        // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
        builder.Services.AddOpenApi();

        var app = builder.Build();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi().AllowAnonymous();
        }

        app.UseHttpsRedirection();
        app.UseMiddleware<CsrfHeaderMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapControllers();
        app.MapDefaultEndpoints(); // /health and /alive, development only

        return app;
    }
}
