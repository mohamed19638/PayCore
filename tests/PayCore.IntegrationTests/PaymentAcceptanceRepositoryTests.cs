using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PayCore.Application.Interfaces.Payments.Acceptance;
using PayCore.Application.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.MerchantAccess;
using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Execution;
using PayCore.Domain.Modules.Payments.Outbox;
using PayCore.Infrastructure.Data;
using PayCore.Infrastructure.Modules.MerchantAccess;
using PayCore.Infrastructure.Modules.Payments.Acceptance;

namespace PayCore.IntegrationTests;

[Collection(PostgreSqlTestGroup.Name)]
public sealed class PaymentAcceptanceRepositoryTests(PostgreSqlFixture fixture)
{
    private static readonly JsonSerializerOptions TestJsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task CreatePaymentAcceptancePersistsPaymentIdempotencyAttemptAndOutbox()
    {
        await fixture.ResetDatabaseAsync();
        await using AppDbContext dbContext = CreateContext();
        await dbContext.Database.MigrateAsync();
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        (Merchant merchant, _) = Merchant.Register("Outbox Shop", now);
        MerchantRepository merchantRepository = new(dbContext);
        await merchantRepository.AddAsync(merchant, CancellationToken.None);

        SqlPaymentAcceptanceRepository repository = new(dbContext);
        CreatePaymentService service = new(repository, TimeProvider.System);
        CreatePaymentResult result = await service.CreateAsync(
            merchant.Id,
            Money.Create(4999, "EGP"),
            SandboxPaymentTokens.Approved,
            "outbox-acceptance-key-01",
            CancellationToken.None);

        Assert.Equal(CreatePaymentOutcome.Created, result.Outcome);
        Payment payment = Assert.IsType<Payment>(result.Payment);
        dbContext.ChangeTracker.Clear();
        IdempotencyRecord record = await dbContext.IdempotencyRecords.AsNoTracking().SingleAsync();
        PaymentAttempt attempt = await dbContext.PaymentAttempts.AsNoTracking().SingleAsync();
        OutboxMessage outboxMessage = await dbContext.OutboxMessages.AsNoTracking().SingleAsync();
        PaymentExecutionRequested executionRequested = Assert.IsType<PaymentExecutionRequested>(
            JsonSerializer.Deserialize<PaymentExecutionRequested>(
                outboxMessage.PayloadJson,
                TestJsonOptions));

        Assert.Equal(1, await dbContext.Payments.CountAsync());
        Assert.Equal(payment.Id, record.ResourceId);
        Assert.Equal(payment.Id, attempt.PaymentId);
        Assert.Equal($"pay-{payment.Id:N}", attempt.ExternalReference);
        Assert.Equal("ExecutePayment", outboxMessage.EventType);
        Assert.Equal("payments.execute", outboxMessage.RoutingKey);
        Assert.Equal(payment.Id, executionRequested.PaymentId);
        Assert.Equal(merchant.Id, executionRequested.MerchantId);
        Assert.Equal(attempt.Id, executionRequested.AttemptId);
        Assert.Equal(attempt.ExternalReference, executionRequested.ExternalReference);
        Assert.Equal(payment.Amount.AmountMinor, executionRequested.AmountMinor);
        Assert.Equal(payment.Amount.Currency, executionRequested.Currency);
        Assert.Equal(payment.PaymentToken, executionRequested.PaymentToken);
    }

    [Fact]
    public async Task ConcurrentDuplicateInsertRollsBackLosingPaymentAttemptAndOutbox()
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
        (Payment firstPayment, IdempotencyRecord firstRecord, PaymentAttempt firstAttempt, OutboxMessage firstOutboxMessage) = CreateInsert(
            merchant.Id,
            keyHash,
            requestHash,
            now);
        (Payment secondPayment, IdempotencyRecord secondRecord, PaymentAttempt secondAttempt, OutboxMessage secondOutboxMessage) = CreateInsert(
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
                firstAttempt,
                firstOutboxMessage,
                CancellationToken.None),
            secondRepository.InsertPaymentWithIdempotencyAsync(
                secondPayment,
                secondRecord,
                secondAttempt,
                secondOutboxMessage,
                CancellationToken.None));

        Assert.Equal(1, outcomes.Count(outcome => outcome == PaymentInsertOutcome.Inserted));
        Assert.Equal(1, outcomes.Count(outcome => outcome == PaymentInsertOutcome.DuplicateKey));

        await using AppDbContext verificationContext = CreateContext();
        Assert.Equal(1, await verificationContext.Payments.CountAsync(payment => payment.MerchantId == merchant.Id));
        Assert.Equal(1, await verificationContext.IdempotencyRecords.CountAsync(record => record.MerchantId == merchant.Id));
        Assert.Equal(1, await verificationContext.PaymentAttempts.CountAsync(attempt => attempt.MerchantId == merchant.Id));
        Assert.Equal(1, await verificationContext.OutboxMessages.CountAsync());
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

    private static (
        Payment Payment,
        IdempotencyRecord Record,
        PaymentAttempt Attempt,
        OutboxMessage OutboxMessage) CreateInsert(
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
        PaymentAttempt attempt = PaymentAttempt.Create(payment.Id, merchantId, now);
        PaymentExecutionRequested executionRequested = new(
            payment.Id,
            merchantId,
            attempt.Id,
            attempt.ExternalReference,
            payment.Amount.AmountMinor,
            payment.Amount.Currency,
            payment.PaymentToken);
        string payloadJson = JsonSerializer.Serialize(
            executionRequested,
            TestJsonOptions);
        OutboxMessage outboxMessage = OutboxMessage.Create(
            "ExecutePayment",
            "payments.execute",
            payloadJson,
            now);
        return (payment, record, attempt, outboxMessage);
    }

    private AppDbContext CreateContext()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.ConnectionString)
            .Options;

        return new AppDbContext(options);
    }
}
