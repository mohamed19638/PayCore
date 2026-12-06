using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayCore.Domain.Modules.MerchantAccess;
using PayCore.Domain.Modules.Payments.Acceptance;

namespace PayCore.Infrastructure.Modules.Payments.Acceptance;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        _ = builder.ToTable("payments");
        _ = builder.HasKey(payment => payment.Id);
        _ = builder.Property(payment => payment.Id).ValueGeneratedNever();
        _ = builder.Property(payment => payment.MerchantId).IsRequired();
        _ = builder.ComplexProperty(payment => payment.Amount, amount =>
        {
            _ = amount.Property(value => value.AmountMinor).HasColumnName("AmountMinor").IsRequired();
            _ = amount.Property(value => value.Currency).HasColumnName("Currency").HasMaxLength(3).IsRequired();
        });
        _ = builder.Property(payment => payment.PaymentToken).HasMaxLength(64).IsRequired();
        _ = builder.Property(payment => payment.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        _ = builder.Property(payment => payment.CreatedAtUtc).IsRequired();
        _ = builder.Property(payment => payment.UpdatedAtUtc).IsRequired();
        _ = builder.HasOne<Merchant>().WithMany().HasForeignKey(payment => payment.MerchantId).OnDelete(DeleteBehavior.Restrict);
        _ = builder.HasIndex(payment => new { payment.MerchantId, payment.CreatedAtUtc, payment.Id });
    }
}
