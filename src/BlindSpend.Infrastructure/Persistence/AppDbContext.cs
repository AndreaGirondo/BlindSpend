using BlindSpend.Domain.Accounts;
using BlindSpend.Domain.AiExchanges;
using BlindSpend.Domain.Categories;
using BlindSpend.Domain.Transactions;
using BlindSpend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BlindSpend.Infrastructure.Persistence;

// IdentityUserContext adds the sign-in tables (users, no roles: every user has the same rights).
public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityUserContext<AppUser, Guid>(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<CategoryRule> CategoryRules => Set<CategoryRule>();
    public DbSet<MccMapping> MccMappings => Set<MccMapping>();
    public DbSet<AiExchangeLog> AiExchangeLogs => Set<AiExchangeLog>();

    // Mapping lives in one IEntityTypeConfiguration<T> per entity (Configurations folder).
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder); // Identity tables
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
