using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayCore.Domain.Modules.MerchantAccess;

namespace PayCore.Infrastructure.Modules.MerchantAccess;

public sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> builder)
    {
        _ = builder.ToTable("api_keys");
        _ = builder.HasKey(apiKey => apiKey.Id);
        _ = builder.Property(apiKey => apiKey.Id).ValueGeneratedNever();
        _ = builder.HasIndex(apiKey => apiKey.KeyId).IsUnique();
        _ = builder.Property(apiKey => apiKey.KeyId).HasMaxLength(16).IsRequired();
        _ = builder.Property(apiKey => apiKey.SecretHash).HasMaxLength(32).IsRequired();
        _ = builder.Property(apiKey => apiKey.IsRevoked).IsRequired();
        _ = builder.Property(apiKey => apiKey.RevokedAtUtc);
        _ = builder.Property(apiKey => apiKey.CreatedAtUtc).IsRequired();
    }
}
