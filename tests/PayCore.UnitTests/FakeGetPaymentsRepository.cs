using PayCore.Application.Interfaces.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Execution;
using PayCore.Domain.Modules.Payments.Outbox;

namespace PayCore.UnitTests;

public sealed class FakeGetPaymentsRepository : IPaymentAcceptanceRepository
{
    private readonly List<Payment> _payments = [];

    public void Add(params Payment[] payments)
    {
        _payments.AddRange(payments);
    }

    public Task<IdempotencyRecord?> FindIdempotencyRecordAsync(
        Guid merchantId,
        IdempotencyOperationScope operationScope,
        byte[] keyHash,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<IdempotencyRecord?>(null);
    }

    public Task<PaymentInsertOutcome> InsertPaymentWithIdempotencyAsync(
        Payment payment,
        IdempotencyRecord idempotencyRecord,
        PaymentAttempt paymentAttempt,
        OutboxMessage outboxMessage,
        CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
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

        IReadOnlyList<Payment> results = [.. query
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .ThenByDescending(payment => payment.Id)
            .Take(pageSize)];
        return Task.FromResult(results);
    }
}
