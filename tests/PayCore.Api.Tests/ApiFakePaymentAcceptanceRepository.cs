using PayCore.Application.Interfaces.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Execution;
using PayCore.Domain.Modules.Payments.Outbox;

namespace PayCore.Api.Tests;

public sealed class ApiFakePaymentAcceptanceRepository : IPaymentAcceptanceRepository
{
    private readonly List<Payment> _payments = [];
    private readonly List<IdempotencyRecord> _records = [];

    public void AddPayments(params Payment[] payments)
    {
        _payments.AddRange(payments);
    }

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
        bool duplicate = _records.Any(existing =>
            existing.MerchantId == idempotencyRecord.MerchantId
                && existing.OperationScope == idempotencyRecord.OperationScope
                && existing.KeyHash.SequenceEqual(idempotencyRecord.KeyHash));
        if (duplicate)
        {
            return Task.FromResult(PaymentInsertOutcome.DuplicateKey);
        }

        _payments.Add(payment);
        _records.Add(idempotencyRecord);
        return Task.FromResult(PaymentInsertOutcome.Inserted);
    }

    public Task<Payment?> FindPaymentAsync(Guid merchantId, Guid paymentId, CancellationToken cancellationToken)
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
        IEnumerable<Payment> query = _payments.Where(payment => payment.MerchantId == merchantId);
        if (beforeCreatedAtUtc is not null && beforeId is not null)
        {
            DateTimeOffset cursorTime = beforeCreatedAtUtc.Value;
            Guid cursorId = beforeId.Value;
            query = query.Where(payment => payment.CreatedAtUtc < cursorTime
                || (payment.CreatedAtUtc == cursorTime && payment.Id.CompareTo(cursorId) < 0));
        }

        IReadOnlyList<Payment> result = [.. query
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .ThenByDescending(payment => payment.Id)
            .Take(pageSize)];
        return Task.FromResult(result);
    }
}
