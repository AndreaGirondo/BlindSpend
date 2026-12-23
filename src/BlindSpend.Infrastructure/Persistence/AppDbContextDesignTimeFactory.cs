using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BlindSpend.Infrastructure.Persistence;

// Used only by "dotnet ef" to generate migrations: no database connection is opened.
public sealed class AppDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=blindspend_design")
            .Options;

        return new AppDbContext(options, new NoCurrentUser());
    }
}
