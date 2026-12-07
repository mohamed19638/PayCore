using System.Text.Json;
using PayCore.Application.Interfaces.Payments.Acceptance;
using PayCore.Application.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Execution;
using PayCore.Domain.Modules.Payments.Outbox;

namespace PayCore.UnitTests;

public sealed class CreatePaymentServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions TestJsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task CreateAsyncCreatesPaymentAndIdempotencyRecord()
    {
        FakePaymentAcceptanceRepository repository = new();
        CreatePaymentService service = new(repository, new FixedTimeProvider(Now));

        CreatePaymentResult result = await service.CreateAsync(
            Guid.NewGuid(),
            Money.Create(1000, "EGP"),
            SandboxPaymentTokens.Approved,
            "idem-key-payment-001",
            CancellationToken.None);

        Assert.Equal(CreatePaymentOutcome.Created, result.Outcome);
        Payment payment = Assert.IsType<Payment>(result.Payment);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.NotNull(repository.Record);
        Assert.Equal(payment.Id, repository.Record.ResourceId);
        PaymentAttempt attempt = Assert.IsType<PaymentAttempt>(repository.RecordedPaymentAttempt);
        OutboxMessage outboxMessage = Assert.IsType<OutboxMessage>(repository.RecordedOutboxMessage);
        PaymentExecutionRequested executionRequested = Assert.IsType<PaymentExecutionRequested>(
            JsonSerializer.Deserialize<PaymentExecutionRequested>(
                outboxMessage.PayloadJson,
                TestJsonOptions));
        Assert.Equal(payment.Id, attempt.PaymentId);
        Assert.Equal(payment.Id, executionRequested.PaymentId);
        Assert.Equal(attempt.Id, executionRequested.AttemptId);
        Assert.Equal(attempt.ExternalReference, executionRequested.ExternalReference);
        Assert.Equal("ExecutePayment", outboxMessage.EventType);
        Assert.Equal("payments.execute", outboxMessage.RoutingKey);
    }

    [Fact]
    public async Task CreateAsyncReplaysSameRequestAndReturnsOriginalPayment()
    {
        FakePaymentAcceptanceRepository repository = new();
        CreatePaymentService service = new(repository, new FixedTimeProvider(Now));
        Guid merchantId = Guid.NewGuid();
        CreatePaymentResult created = await service.CreateAsync(
            merchantId,
            Money.Create(1000, "EGP"),
            SandboxPaymentTokens.Approved,
            "idem-key-payment-002",
            CancellationToken.None);

        CreatePaymentResult replay = await service.CreateAsync(
            merchantId,
            Money.Create(1000, "EGP"),
            SandboxPaymentTokens.Approved,
            "idem-key-payment-002",
            CancellationToken.None);

        Assert.Equal(CreatePaymentOutcome.Replayed, replay.Outcome);
        Assert.Same(created.Payment, replay.Payment);
        Assert.Equal(1, repository.InsertCount);
    }

    [Fact]
    public async Task CreateAsyncReturnsConflictWhenRequestDiffersForSameKey()
    {
        FakePaymentAcceptanceRepository repository = new();
        CreatePaymentService service = new(repository, new FixedTimeProvider(Now));
        Guid merchantId = Guid.NewGuid();
        _ = await service.CreateAsync(
            merchantId,
            Money.Create(1000, "EGP"),
            SandboxPaymentTokens.Approved,
            "idem-key-payment-003",
            CancellationToken.None);

        CreatePaymentResult conflict = await service.CreateAsync(
            merchantId,
            Money.Create(1001, "EGP"),
            SandboxPaymentTokens.Approved,
            "idem-key-payment-003",
            CancellationToken.None);

        Assert.Equal(CreatePaymentOutcome.Conflict, conflict.Outcome);
        Assert.Null(conflict.Payment);
        Assert.Equal(1, repository.InsertCount);
    }

    [Fact]
    public async Task CreateAsyncRecoversConcurrentDuplicateAsReplay()
    {
        FakePaymentAcceptanceRepository repository = new() { ReturnDuplicateOnNextInsert = true };
        CreatePaymentService service = new(repository, new FixedTimeProvider(Now));

        CreatePaymentResult result = await service.CreateAsync(
            Guid.NewGuid(),
            Money.Create(1000, "EGP"),
            SandboxPaymentTokens.Approved,
            "idem-key-payment-004",
            CancellationToken.None);

        Assert.Equal(CreatePaymentOutcome.Replayed, result.Outcome);
        Assert.NotNull(result.Payment);
        Assert.Equal(1, repository.InsertCount);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }

    private sealed class FakePaymentAcceptanceRepository : IPaymentAcceptanceRepository
    {
        private readonly List<Payment> _payments = [];
        private readonly List<IdempotencyRecord> _records = [];

        public bool ReturnDuplicateOnNextInsert { get; init; }

        public int InsertCount { get; private set; }

        public IdempotencyRecord? Record => _records.SingleOrDefault();

        public PaymentAttempt? RecordedPaymentAttempt { get; private set; }

        public OutboxMessage? RecordedOutboxMessage { get; private set; }

        public Task<IdempotencyRecord?> FindIdempotencyRecordAsync(
            Guid merchantId,
            IdempotencyOperationScope operationScope,
            byte[] keyHash,
            CancellationToken cancellationToken)
        {
            IdempotencyRecord? record = _records.SingleOrDefault(candidate =>
                candidate.MerchantId == merchantId
                    && candidate.OperationScope == operationScope
                    && candidate.KeyHash.SequenceEqual(keyHash));
            return Task.FromResult(record);
        }

        public Task<PaymentInsertOutcome> InsertPaymentWithIdempotencyAsync(
            Payment payment,
            IdempotencyRecord idempotencyRecord,
            PaymentAttempt paymentAttempt,
            OutboxMessage outboxMessage,
            CancellationToken cancellationToken)
        {
            InsertCount++;
            if (ReturnDuplicateOnNextInsert)
            {
                Payment originalPayment = Payment.Create(
                    payment.MerchantId,
                    payment.Amount,
                    payment.PaymentToken,
                    Now.AddSeconds(-1));
                IdempotencyRecord originalRecord = IdempotencyRecord.Create(
                    idempotencyRecord.MerchantId,
                    idempotencyRecord.OperationScope,
                    idempotencyRecord.KeyHash,
                    idempotencyRecord.RequestHash,
                    originalPayment.Id,
                    Now.AddSeconds(-1));
                _payments.Add(originalPayment);
                _records.Add(originalRecord);
                return Task.FromResult(PaymentInsertOutcome.DuplicateKey);
            }

            _payments.Add(payment);
            _records.Add(idempotencyRecord);
            RecordedPaymentAttempt = paymentAttempt;
            RecordedOutboxMessage = outboxMessage;
            return Task.FromResult(PaymentInsertOutcome.Inserted);
        }

        public Task<Payment?> FindPaymentAsync(
            Guid merchantId,
            Guid paymentId,
            CancellationToken cancellationToken)
        {
            Payment? payment = _payments.SingleOrDefault(candidate =>
                candidate.MerchantId == merchantId && candidate.Id == paymentId);
            return Task.FromResult(payment);
        }

        public Task<IReadOnlyList<Payment>> ListPaymentsCursorAsync(
            Guid merchantId,
            DateTimeOffset? beforeCreatedAtUtc,
            Guid? beforeId,
            int pageSize,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<Payment> payments = [.. _payments
                .Where(payment => payment.MerchantId == merchantId)
            ];
            return Task.FromResult(payments);
        }
    }
}
