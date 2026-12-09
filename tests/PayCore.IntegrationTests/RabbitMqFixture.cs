using PayCore.Infrastructure.Messaging;
using Testcontainers.RabbitMq;

namespace PayCore.IntegrationTests;

public sealed class RabbitMqFixture : IAsyncLifetime
{
    public const string Username = "paycore-test";
    public const string Password = "paycore-test-password";

    private readonly RabbitMqContainer _container = new RabbitMqBuilder()
        .WithUsername(Username)
        .WithPassword(Password)
        .Build();

    public string Host => _container.Hostname;

    public int Port => _container.GetMappedPublicPort(5672);

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();
    }

    public RabbitMqOptions CreateOptions()
    {
        string suffix = Guid.NewGuid().ToString("N");

        return new RabbitMqOptions
        {
            Host = Host,
            Port = Port,
            Username = Username,
            Password = Password,
            Exchange = $"paycore.test.{suffix}",
            DeadLetterExchange = $"paycore.test.{suffix}.dlx",
            PaymentQueue = $"paycore.test.{suffix}.payments",
            PaymentDeadLetterQueue = $"paycore.test.{suffix}.payments.dlq",
            MaxRetries = 3,
            RetryBackoffMilliseconds = 10
        };
    }
}
