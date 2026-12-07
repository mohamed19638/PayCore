using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Execution;
using PayCore.Domain.Modules.Payments.Outbox;

namespace PayCore.Application.Interfaces.Payments.Acceptance;

public interface IPaymentAcceptanceRepository
{
    Task<IdempotencyRecord?> FindIdempotencyRecordAsync(
        Guid merchantId,
        IdempotencyOperationScope operationScope,
        byte[] keyHash,
        CancellationToken cancellationToken);

    Task<PaymentInsertOutcome> InsertPaymentWithIdempotencyAsync(
        Payment payment,
        IdempotencyRecord idempotencyRecord,
        PaymentAttempt paymentAttempt,
        OutboxMessage outboxMessage,
        CancellationToken cancellationToken);

    Task<Payment?> FindPaymentAsync(
        Guid merchantId,
        Guid paymentId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Payment>> ListPaymentsCursorAsync(
        Guid merchantId,
        DateTimeOffset? beforeCreatedAtUtc,
        Guid? beforeId,
        int pageSize,
        CancellationToken cancellationToken);
}
