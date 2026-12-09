namespace PayCore.Application.Modules.Payments.Outbox;

public interface IOutboxRepository
{
    Task<IReadOnlyList<OutboxBatchItem>> ClaimBatchAsync(
        int batchSize,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken);

    Task<bool> MarkPublishedAsync(
        Guid messageId,
        Guid lockToken,
        DateTimeOffset publishedAtUtc,
        CancellationToken cancellationToken);

    Task<bool> RecordFailureAsync(
        Guid messageId,
        Guid lockToken,
        string failureReason,
        CancellationToken cancellationToken);
}
