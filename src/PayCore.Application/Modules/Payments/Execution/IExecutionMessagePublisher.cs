namespace PayCore.Application.Modules.Payments.Execution;

public interface IExecutionMessagePublisher
{
    Task PublishAsync(
        string eventType,
        string routingKey,
        string payloadJson,
        Guid messageId,
        CancellationToken ct);
}
