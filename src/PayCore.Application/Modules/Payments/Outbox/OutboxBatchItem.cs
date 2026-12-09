namespace PayCore.Application.Modules.Payments.Outbox;

public sealed record OutboxBatchItem(
    Guid Id,
    string EventType,
    string RoutingKey,
    string PayloadJson,
    Guid LockToken);
