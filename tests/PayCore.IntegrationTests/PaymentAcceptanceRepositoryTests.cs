using Microsoft.EntityFrameworkCore;
using PayCore.Application.Interfaces.Payments.Acceptance;
using PayCore.Domain.Modules.MerchantAccess;
using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Infrastructure.Data;
using PayCore.Infrastructure.Modules.MerchantAccess;
using PayCore.Infrastructure.Modules.Payments.Acceptance;

namespace PayCore.IntegrationTests;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class PaymentAcceptanceRepositoryTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task ConcurrentInsertsWithSameIdempotencyKeyPersistOnlyOnePayment()
    {
        await fixture.ResetDatabaseAsync();
        await using AppDbContext setupContext = CreateContext();
        await setupContext.Database.MigrateAsync();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, _) = Merchant.Register("Concurrent Shop", now);
        MerchantRepository merchantRepository = new(setupContext);
        await merchantRepository.AddAsync(merchant, CancellationToken.None);

        byte[] keyHash = RequestHasher.HashIdempotencyKey("concurrency-key-1234");
        byte[] requestHash = RequestHasher.HashPaymentRequest(
            4999,
            "EGP",
            SandboxPaymentTokens.Approved);
        (Payment firstPayment, IdempotencyRecord firstRecord) = CreateInsert(
            merchant.Id,
            keyHash,
            requestHash,
            now);
        (Payment secondPayment, IdempotencyRecord secondRecord) = CreateInsert(
            merchant.Id,
            keyHash,
            requestHash,
            now);

        await using AppDbContext firstContext = CreateContext();
        await using AppDbContext secondContext = CreateContext();
        SqlPaymentAcceptanceRepository firstRepository = new(firstContext);
        SqlPaymentAcceptanceRepository secondRepository = new(secondContext);

        PaymentInsertOutcome[] outcomes = await Task.WhenAll(
            firstRepository.InsertPaymentWithIdempotencyAsync(
                firstPayment,
                firstRecord,
                CancellationToken.None),
            secondRepository.InsertPaymentWithIdempotencyAsync(
                secondPayment,
                secondRecord,
                CancellationToken.None));

        Assert.Equal(1, outcomes.Count(outcome => outcome == PaymentInsertOutcome.Inserted));
        Assert.Equal(1, outcomes.Count(outcome => outcome == PaymentInsertOutcome.DuplicateKey));

        await using AppDbContext verificationContext = CreateContext();
        Assert.Equal(1, await verificationContext.Payments.CountAsync(payment => payment.MerchantId == merchant.Id));
        Assert.Equal(1, await verificationContext.IdempotencyRecords.CountAsync(record => record.MerchantId == merchant.Id));
    }

    [Fact]
    public async Task ReadMethodsAreMerchantScopedAndCursorOrdered()
    {
        await fixture.ResetDatabaseAsync();
        await using AppDbContext setupContext = CreateContext();
        await setupContext.Database.MigrateAsync();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, _) = Merchant.Register("Paging Shop", now);
        (Merchant otherMerchant, _) = Merchant.Register("Other Shop", now);
        MerchantRepository merchantRepository = new(setupContext);
        await merchantRepository.AddAsync(merchant, CancellationToken.None);
        await merchantRepository.AddAsync(otherMerchant, CancellationToken.None);

        Payment firstPayment = Payment.Create(merchant.Id, Money.Create(100, "EGP"), SandboxPaymentTokens.Approved, now);
        Payment secondPayment = Payment.Create(merchant.Id, Money.Create(200, "EGP"), SandboxPaymentTokens.Approved, now.AddSeconds(1));
        Payment otherPayment = Payment.Create(otherMerchant.Id, Money.Create(300, "EGP"), SandboxPaymentTokens.Approved, now.AddSeconds(2));
        byte[] firstKeyHash = RequestHasher.HashIdempotencyKey("paging-key-first-123");
        byte[] secondKeyHash = RequestHasher.HashIdempotencyKey("paging-key-second-12");
        byte[] payloadHash = RequestHasher.HashPaymentRequest(100, "EGP", SandboxPaymentTokens.Approved);
        setupContext.Payments.AddRange(firstPayment, secondPayment, otherPayment);
        setupContext.IdempotencyRecords.AddRange(
            IdempotencyRecord.Create(merchant.Id, IdempotencyOperationScope.CreatePayment, firstKeyHash, payloadHash, firstPayment.Id, now),
            IdempotencyRecord.Create(merchant.Id, IdempotencyOperationScope.CreatePayment, secondKeyHash, payloadHash, secondPayment.Id, now));
        _ = await setupContext.SaveChangesAsync();

        await using AppDbContext queryContext = CreateContext();
        SqlPaymentAcceptanceRepository repository = new(queryContext);
        IReadOnlyList<Payment> firstPage = await repository.ListPaymentsCursorAsync(
            merchant.Id,
            null,
            null,
            1,
            CancellationToken.None);
        Payment firstPagePayment = Assert.Single(firstPage);
        IReadOnlyList<Payment> secondPage = await repository.ListPaymentsCursorAsync(
            merchant.Id,
            firstPagePayment.CreatedAtUtc,
            firstPagePayment.Id,
            1,
            CancellationToken.None);
        Payment? foundPayment = await repository.FindPaymentAsync(merchant.Id, firstPayment.Id, CancellationToken.None);
        Payment? hiddenPayment = await repository.FindPaymentAsync(merchant.Id, otherPayment.Id, CancellationToken.None);
        IdempotencyRecord? foundRecord = await repository.FindIdempotencyRecordAsync(
            merchant.Id,
            IdempotencyOperationScope.CreatePayment,
            firstKeyHash,
            CancellationToken.None);

        Assert.Equal(secondPayment.Id, firstPagePayment.Id);
        Assert.Equal(firstPayment.Id, Assert.Single(secondPage).Id);
        Assert.NotNull(foundPayment);
        Assert.Null(hiddenPayment);
        Assert.NotNull(foundRecord);
        Assert.Empty(queryContext.ChangeTracker.Entries());
    }

    private static (Payment Payment, IdempotencyRecord Record) CreateInsert(
        Guid merchantId,
        byte[] keyHash,
        byte[] requestHash,
        DateTimeOffset now)
    {
        Payment payment = Payment.Create(
            merchantId,
            Money.Create(4999, "EGP"),
            SandboxPaymentTokens.Approved,
            now);
        IdempotencyRecord record = IdempotencyRecord.Create(
            merchantId,
            IdempotencyOperationScope.CreatePayment,
            keyHash,
            requestHash,
            payment.Id,
            now);
        return (payment, record);
    }

    private AppDbContext CreateContext()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.ConnectionString)
            .Options;

        return new AppDbContext(options);
    }
}
