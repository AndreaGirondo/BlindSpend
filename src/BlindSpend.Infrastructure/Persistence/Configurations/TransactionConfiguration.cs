using BlindSpend.Domain.Accounts;
using BlindSpend.Domain.Categories;
using BlindSpend.Domain.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BlindSpend.Infrastructure.Persistence.Configurations;

public class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.Provider).HasMaxLength(50);
        builder.Property(t => t.ExternalId).HasMaxLength(200);
        builder.HasIndex(t => new { t.AccountId, t.Provider, t.ExternalId }).IsUnique(); // deduplication key: two users may import the same bank

        // numeric(19,4): exact, and enough decimals for every ISO 4217 currency (e.g. BHD has 3).
        builder.Property(t => t.Amount).HasPrecision(19, 4);
        builder.Property(t => t.Currency).HasMaxLength(3).IsFixedLength();

        builder.Property(t => t.RawLabel).HasMaxLength(500);
        builder.Property(t => t.Merchant).HasMaxLength(200);
        builder.Property(t => t.Mcc).HasMaxLength(4).IsFixedLength();
        builder.Property(t => t.ProviderCategory).HasMaxLength(100);

        // Enums stored as text: readable in SQL and safe if values are ever reordered.
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.CategorySource).HasConversion<string>().HasMaxLength(20);

        builder.HasOne<Account>().WithMany().HasForeignKey(t => t.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Category>().WithMany().HasForeignKey(t => t.CategoryId).OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(t => new { t.AccountId, t.BookingDate }); // spending queries filter by account and period
    }
}
