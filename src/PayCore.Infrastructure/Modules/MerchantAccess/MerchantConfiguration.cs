using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.Infrastructure.Modules.MerchantAccess;

public sealed class MerchantConfiguration : IEntityTypeConfiguration<Merchant>
{
    public void Configure(EntityTypeBuilder<Merchant> builder)
    {
        _ = builder.ToTable("merchants");
        _ = builder.HasKey(merchant => merchant.Id);
        _ = builder.Property(merchant => merchant.Id).ValueGeneratedNever();
        _ = builder.Property(merchant => merchant.Name).HasMaxLength(100).IsRequired();
        _ = builder.Property(merchant => merchant.IsActive).IsRequired();
        _ = builder.Property(merchant => merchant.CreatedAtUtc).IsRequired();
        _ = builder.HasMany(merchant => merchant.ApiKeys)
            .WithOne()
            .HasForeignKey(apiKey => apiKey.MerchantId)
            .OnDelete(DeleteBehavior.Restrict);
        _ = builder.Navigation(merchant => merchant.ApiKeys)
            .HasField("_apiKeys")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
