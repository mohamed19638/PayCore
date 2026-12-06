using Microsoft.EntityFrameworkCore;
using PayCore.Domain.Modules.MerchantAccess;
using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Execution;
using PayCore.Domain.Modules.Payments.Outbox;
using PayCore.Infrastructure.Modules.MerchantAccess;
using PayCore.Infrastructure.Modules.Payments.Acceptance;
using PayCore.Infrastructure.Modules.Payments.Execution;
using PayCore.Infrastructure.Modules.Payments.Outbox;

namespace PayCore.Infrastructure.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Merchant> Merchants => Set<Merchant>();

    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<PaymentAttempt> PaymentAttempts => Set<PaymentAttempt>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        _ = modelBuilder.ApplyConfiguration(new MerchantConfiguration());
        _ = modelBuilder.ApplyConfiguration(new ApiKeyConfiguration());
        _ = modelBuilder.ApplyConfiguration(new PaymentConfiguration());
        _ = modelBuilder.ApplyConfiguration(new IdempotencyRecordConfiguration());
        _ = modelBuilder.ApplyConfiguration(new PaymentAttemptConfiguration());
        _ = modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
    }
}
