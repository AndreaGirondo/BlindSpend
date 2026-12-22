using BlindSpend.Api;
using BlindSpend.Infrastructure;

var app = ApiApplication.Build(args);

if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync(app.Configuration);
}

app.Run();
