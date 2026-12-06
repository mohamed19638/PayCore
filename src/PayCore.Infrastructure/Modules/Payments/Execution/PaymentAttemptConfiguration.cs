using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayCore.Domain.Modules.MerchantAccess;
using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Execution;

namespace PayCore.Infrastructure.Modules.Payments.Execution;

public sealed class PaymentAttemptConfiguration : IEntityTypeConfiguration<PaymentAttempt>
{
    public void Configure(EntityTypeBuilder<PaymentAttempt> builder)
    {
        _ = builder.ToTable("payment_attempts");
        _ = builder.HasKey(attempt => attempt.Id);
        _ = builder.Property(attempt => attempt.Id).ValueGeneratedNever();
        _ = builder.Property(attempt => attempt.PaymentId).IsRequired();
        _ = builder.Property(attempt => attempt.MerchantId).IsRequired();
        _ = builder.Property(attempt => attempt.ExternalReference).HasMaxLength(40).IsRequired();
        _ = builder.Property(attempt => attempt.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        _ = builder.Property(attempt => attempt.RetryCount).IsRequired();
        _ = builder.Property(attempt => attempt.LeaseToken);
        _ = builder.Property(attempt => attempt.LeaseExpiresAtUtc);
        _ = builder.Property(attempt => attempt.FailureReason).HasMaxLength(500);
        _ = builder.Property(attempt => attempt.CreatedAtUtc).IsRequired();
        _ = builder.HasOne<Payment>().WithMany().HasForeignKey(attempt => attempt.PaymentId).OnDelete(DeleteBehavior.Restrict);
        _ = builder.HasOne<Merchant>().WithMany().HasForeignKey(attempt => attempt.MerchantId).OnDelete(DeleteBehavior.Restrict);
        _ = builder.HasIndex(attempt => attempt.ExternalReference).IsUnique();
        _ = builder.HasIndex(attempt => attempt.PaymentId).IsUnique();
        _ = builder.HasIndex(attempt => new { attempt.Status, attempt.LeaseExpiresAtUtc, attempt.RetryCount });
    }
}
