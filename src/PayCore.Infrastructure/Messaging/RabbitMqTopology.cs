using RabbitMQ.Client;

namespace PayCore.Infrastructure.Messaging;

public static class RabbitMqTopology
{
    public const string PaymentRoutingKey = "payments.execute";
    public const string PaymentDeadLetterRoutingKey = "payments.execute.failed";

    public static async Task DeclareAsync( // make sure the exchange and queues exist before publishing or consuming messages
        IChannel channel,
        RabbitMqOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(options);

        await channel.ExchangeDeclareAsync(
            options.Exchange, // name of the channel, like a topic or queue name
            ExchangeType.Direct,
            durable: true, // make sure the exchange survives broker restarts
            cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            options.DeadLetterExchange, // name of the channel, like a topic or queue name
            ExchangeType.Direct,
            durable: true,
            cancellationToken: cancellationToken);

        _ = await channel.QueueDeclareAsync(
            options.PaymentDeadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            options.PaymentDeadLetterQueue,
            options.DeadLetterExchange,
            PaymentDeadLetterRoutingKey,
            cancellationToken: cancellationToken);

        Dictionary<string, object?> queueArguments = new()
        {
            ["x-dead-letter-exchange"] = options.DeadLetterExchange,
            ["x-dead-letter-routing-key"] = PaymentDeadLetterRoutingKey
        };

        _ = await channel.QueueDeclareAsync(
            options.PaymentQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: queueArguments,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            options.PaymentQueue,
            options.Exchange,
            PaymentRoutingKey,
            cancellationToken: cancellationToken);
    }
}
