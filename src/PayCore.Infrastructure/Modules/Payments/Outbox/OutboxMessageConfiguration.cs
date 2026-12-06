using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayCore.Domain.Modules.Payments.Outbox;

namespace PayCore.Infrastructure.Modules.Payments.Outbox;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        _ = builder.ToTable("outbox_messages");
        _ = builder.HasKey(message => message.Id);
        _ = builder.Property(message => message.Id).ValueGeneratedNever();
        _ = builder.Property(message => message.EventType).HasMaxLength(128).IsRequired();
        _ = builder.Property(message => message.RoutingKey).HasMaxLength(128).IsRequired();
        _ = builder.Property(message => message.PayloadJson).HasColumnType("text").IsRequired();
        _ = builder.Property(message => message.CreatedAtUtc).IsRequired();
        _ = builder.Property(message => message.LockToken);
        _ = builder.Property(message => message.LockedUntilUtc);
        _ = builder.Property(message => message.PublishedAtUtc);
        _ = builder.Property(message => message.AttemptCount).IsRequired();
        _ = builder.Property(message => message.LastError).HasMaxLength(2000);
        _ = builder.HasIndex(message => new
            {
                message.PublishedAtUtc,
                message.LockedUntilUtc,
                message.CreatedAtUtc
            })
            .HasDatabaseName("IX_outbox_unpublished_claim")
            .HasFilter("\"PublishedAtUtc\" IS NULL");
    }
}
