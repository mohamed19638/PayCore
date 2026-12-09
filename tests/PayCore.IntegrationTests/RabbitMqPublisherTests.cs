using System.Text;
using PayCore.Infrastructure.Messaging;
using RabbitMQ.Client;

namespace PayCore.IntegrationTests;

[Collection(RabbitMqCollection.Name)]
public sealed class RabbitMqPublisherTests(RabbitMqFixture fixture)
{
    [Fact]
    public async Task PublishAsyncPublishesPersistentMessageToPaymentQueue()
    {
        RabbitMqOptions options = fixture.CreateOptions();
        Guid messageId = Guid.NewGuid();
        string payloadJson = "{\"paymentId\":\"payment-1\"}";

        await using (RabbitMqPublisher publisher = new(options))
        {
            await publisher.PublishAsync(
                "ExecutePayment",
                RabbitMqTopology.PaymentRoutingKey,
                payloadJson,
                messageId,
                CancellationToken.None);
        }

        ConnectionFactory connectionFactory = new()
        {
            HostName = options.Host,
            Port = options.Port,
            UserName = options.Username,
            Password = options.Password
        };
        await using IConnection connection = await connectionFactory.CreateConnectionAsync();
        await using IChannel channel = await connection.CreateChannelAsync();

        BasicGetResult? result = await channel.BasicGetAsync(options.PaymentQueue, autoAck: true);

        Assert.NotNull(result);
        Assert.Equal(payloadJson, Encoding.UTF8.GetString(result.Body.Span));
        Assert.Equal(messageId.ToString("D"), result.BasicProperties.MessageId);
        Assert.Equal("ExecutePayment", result.BasicProperties.Type);
        Assert.Equal(DeliveryModes.Persistent, result.BasicProperties.DeliveryMode);
    }
}
