using Microsoft.EntityFrameworkCore;
using PayCore.Domain.Modules.MerchantAccess;
using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Execution;
using PayCore.Infrastructure.Data;

namespace PayCore.IntegrationTests;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class PaymentAttemptIntegrationTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task MigrationCreatesPaymentAttemptSchemaAndPersistsAttempt()
    {
        await fixture.ResetDatabaseAsync();
        await using AppDbContext dbContext = CreateContext();
        await dbContext.Database.MigrateAsync();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, _) = Merchant.Register("Attempt Shop", now);
        _ = dbContext.Merchants.Add(merchant);
        Payment payment = Payment.Create(
            merchant.Id,
            Money.Create(1500, "EGP"),
            SandboxPaymentTokens.Approved,
            now);
        _ = dbContext.Payments.Add(payment);
        _ = await dbContext.SaveChangesAsync();

        PaymentAttempt attempt = PaymentAttempt.Create(payment.Id, merchant.Id, now);
        _ = dbContext.PaymentAttempts.Add(attempt);
        _ = await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();

        PaymentAttempt persistedAttempt = Assert.IsType<PaymentAttempt>(
            await dbContext.PaymentAttempts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.PaymentId == payment.Id));
        Assert.Equal(PaymentAttemptStatus.Pending, persistedAttempt.Status);
        Assert.Equal($"pay-{payment.Id:N}", persistedAttempt.ExternalReference);
    }

    private AppDbContext CreateContext()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.ConnectionString)
            .Options;

        return new AppDbContext(options);
    }
}
