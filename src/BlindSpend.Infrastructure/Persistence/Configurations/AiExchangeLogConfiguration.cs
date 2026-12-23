using BlindSpend.Domain.AiExchanges;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BlindSpend.Infrastructure.Persistence.Configurations;

public class AiExchangeLogConfiguration : IEntityTypeConfiguration<AiExchangeLog>
{
    public void Configure(EntityTypeBuilder<AiExchangeLog> builder)
    {
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();

        builder.Property(l => l.Question).HasMaxLength(1000);
        builder.Property(l => l.FunctionCalled).HasMaxLength(100);
        // PayloadSent stays unbounded (text): it must hold exactly what the model received.

        builder.HasIndex(AppDbContext.OwnerId, nameof(AiExchangeLog.CreatedAt)); // the transparency log is read newest first
    }
}
