using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayCore.Domain.Modules.MerchantAccess;
using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.Infrastructure.Modules.Payments.Acceptance;

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        _ = builder.ToTable("idempotency_records");
        _ = builder.HasKey(record => record.Id);
        _ = builder.Property(record => record.Id).ValueGeneratedNever();
        _ = builder.Property(record => record.MerchantId).IsRequired();
        _ = builder.Property(record => record.OperationScope).HasConversion<string>().HasMaxLength(16).IsRequired();
        _ = builder.Property(record => record.KeyHash).HasMaxLength(32).IsRequired();
        _ = builder.Property(record => record.RequestHash).HasMaxLength(32).IsRequired();
        _ = builder.Property(record => record.ResourceId).IsRequired();
        _ = builder.Property(record => record.CreatedAtUtc).IsRequired();
        _ = builder.HasOne<Merchant>().WithMany().HasForeignKey(record => record.MerchantId).OnDelete(DeleteBehavior.Restrict);
        _ = builder.HasIndex(record => new { record.MerchantId, record.OperationScope, record.KeyHash }).IsUnique();
    }
}
