using BlindSpend.Application.Common;
using BlindSpend.Domain.Accounts;
using BlindSpend.Domain.AiExchanges;
using BlindSpend.Domain.Categories;
using BlindSpend.Domain.Transactions;
using BlindSpend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BlindSpend.Infrastructure.Persistence;

// Keeps users apart, in one place: accounts, rules and AI log entries get their owner when saved, and
// every query only sees the current user's rows. No repository has to remember it.
// IdentityUserContext adds the sign-in tables (users, no roles: every user has the same rights).
public class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser currentUser)
    : IdentityUserContext<AppUser, Guid>(options)
{
    // Shadow property: a column the domain classes do not know about.
    public const string OwnerId = "UserId";

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<CategoryRule> CategoryRules => Set<CategoryRule>();
    public DbSet<MccMapping> MccMappings => Set<MccMapping>();
    public DbSet<AiExchangeLog> AiExchangeLogs => Set<AiExchangeLog>();

    // EF Core reads it again for each query, as a SQL parameter.
    private Guid? CurrentUserId => currentUser.Id;

    // Mapping lives in one IEntityTypeConfiguration<T> per entity (Configurations folder).
    // Only the filters are here: they need the current user of this context.
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder); // Identity tables

        ConfigureOwned<Account>(builder);
        ConfigureOwned<CategoryRule>(builder);
        ConfigureOwned<AiExchangeLog>(builder);

        // A transaction belongs to the owner of its account.
        builder.Entity<Transaction>().HasQueryFilter(t =>
            Accounts.Any(a => a.Id == t.AccountId && EF.Property<Guid>(a, OwnerId) == CurrentUserId));

        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    private void ConfigureOwned<T>(ModelBuilder builder) where T : class
    {
        var entity = builder.Entity<T>();
        entity.Property<Guid>(OwnerId);
        entity.HasOne<AppUser>().WithMany().HasForeignKey(OwnerId).OnDelete(DeleteBehavior.Cascade);
        entity.HasQueryFilter(e => EF.Property<Guid>(e, OwnerId) == CurrentUserId);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        SetOwner();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        SetOwner();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void SetOwner()
    {
        var added = ChangeTracker.Entries()
            .Where(e => e.State == EntityState.Added && e.Entity is (Account or CategoryRule or AiExchangeLog));

        foreach (var entry in added)
        {
            entry.Property(OwnerId).CurrentValue = CurrentUserId
                ?? throw new InvalidOperationException("Personal data cannot be saved without a signed-in user.");
        }
    }
}
