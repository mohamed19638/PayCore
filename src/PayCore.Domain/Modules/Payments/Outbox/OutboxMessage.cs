namespace PayCore.Domain.Modules.Payments.Outbox;

public sealed class OutboxMessage
{
    private OutboxMessage()
    {
        EventType = string.Empty;
        RoutingKey = string.Empty;
        PayloadJson = string.Empty;
    }

    private OutboxMessage(
        Guid id,
        string eventType,
        string routingKey,
        string payloadJson,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        EventType = eventType;
        RoutingKey = routingKey;
        PayloadJson = payloadJson;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }

    public string EventType { get; private set; }

    public string RoutingKey { get; private set; }

    public string PayloadJson { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public Guid? LockToken { get; private set; }

    public DateTimeOffset? LockedUntilUtc { get; private set; }

    public DateTimeOffset? PublishedAtUtc { get; private set; }

    public int AttemptCount { get; private set; }

    public string? LastError { get; private set; }

    public static OutboxMessage Create(
        string eventType,
        string routingKey,
        string payloadJson,
        DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadJson);

        DateTimeOffset normalizedCreatedAtUtc = createdAtUtc.ToUniversalTime();
        return new OutboxMessage(
            Guid.CreateVersion7(normalizedCreatedAtUtc),
            eventType.Trim(),
            routingKey.Trim(),
            payloadJson,
            normalizedCreatedAtUtc);
    }
}
