using System.Security.Cryptography;
using System.Text.Json;
using PayCore.Application.Interfaces.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Execution;
using PayCore.Domain.Modules.Payments.Outbox;

namespace PayCore.Application.Modules.Payments.Acceptance;

public sealed class CreatePaymentService
{
    private const string PaymentExecutionEventType = "ExecutePayment";
    private const string PaymentExecutionRoutingKey = "payments.execute";
    private static readonly JsonSerializerOptions EventJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IPaymentAcceptanceRepository _repository;
    private readonly TimeProvider _timeProvider;

    public CreatePaymentService(IPaymentAcceptanceRepository repository, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<CreatePaymentResult> CreateAsync(
        Guid merchantId,
        Money amount,
        string paymentToken,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (merchantId == Guid.Empty)
        {
            throw new ArgumentException("Merchant ID cannot be empty.", nameof(merchantId));
        }

        Money validatedAmount = Money.Create(amount.AmountMinor, amount.Currency);
        ArgumentException.ThrowIfNullOrWhiteSpace(paymentToken);
        string normalizedPaymentToken = paymentToken.Trim();
        if (!SandboxPaymentTokens.IsAllowedSandboxToken(normalizedPaymentToken))
        {
            throw new ArgumentException("Payment token must be an allowed sandbox token.", nameof(paymentToken));
        }

        byte[] keyHash = RequestHasher.HashIdempotencyKey(idempotencyKey);
        byte[] requestHash = RequestHasher.HashPaymentRequest(
            validatedAmount.AmountMinor,
            validatedAmount.Currency,
            normalizedPaymentToken);

        IdempotencyRecord? existingRecord = await _repository.FindIdempotencyRecordAsync(
            merchantId,
            IdempotencyOperationScope.CreatePayment,
            keyHash,
            cancellationToken);
        if (existingRecord is not null)
        {
            return await ResolveExistingAsync(existingRecord, merchantId, requestHash, cancellationToken);
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        Payment payment = Payment.Create(merchantId, validatedAmount, normalizedPaymentToken, now);
        IdempotencyRecord idempotencyRecord = IdempotencyRecord.Create(
            merchantId,
            IdempotencyOperationScope.CreatePayment,
            keyHash,
            requestHash,
            payment.Id,
            now);
        PaymentAttempt paymentAttempt = PaymentAttempt.Create(payment.Id, merchantId, now);
        PaymentExecutionRequested executionRequested = new(
            payment.Id,
            merchantId,
            paymentAttempt.Id,
            paymentAttempt.ExternalReference,
            validatedAmount.AmountMinor,
            validatedAmount.Currency,
            normalizedPaymentToken);
        string payloadJson = JsonSerializer.Serialize(executionRequested, EventJsonOptions);
        OutboxMessage outboxMessage = OutboxMessage.Create(
            PaymentExecutionEventType,
            PaymentExecutionRoutingKey,
            payloadJson,
            now);

        PaymentInsertOutcome insertOutcome = await _repository.InsertPaymentWithIdempotencyAsync(
            payment,
            idempotencyRecord,
            paymentAttempt,
            outboxMessage,
            cancellationToken);
        if (insertOutcome == PaymentInsertOutcome.Inserted)
        {
            return new CreatePaymentResult(CreatePaymentOutcome.Created, payment);
        }

        IdempotencyRecord? concurrentRecord = await _repository.FindIdempotencyRecordAsync(
            merchantId,
            IdempotencyOperationScope.CreatePayment,
            keyHash,
            cancellationToken);
        return concurrentRecord is null
            ? throw new InvalidOperationException("Duplicate idempotency insert did not produce a record.")
            : await ResolveExistingAsync(concurrentRecord, merchantId, requestHash, cancellationToken);
    }

    private async Task<CreatePaymentResult> ResolveExistingAsync(
        IdempotencyRecord record,
        Guid merchantId,
        byte[] requestHash,
        CancellationToken cancellationToken)
    {
        if (!CryptographicOperations.FixedTimeEquals(record.RequestHash, requestHash))
        {
            return new CreatePaymentResult(CreatePaymentOutcome.Conflict, null);
        }

        Payment? existingPayment = await _repository.FindPaymentAsync(
            merchantId,
            record.ResourceId,
            cancellationToken);
        return existingPayment is null
            ? throw new InvalidOperationException("Idempotency record references a missing payment.")
            : new CreatePaymentResult(CreatePaymentOutcome.Replayed, existingPayment);
    }
}
