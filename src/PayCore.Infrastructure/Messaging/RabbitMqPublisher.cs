using System.Text;
using PayCore.Application.Modules.Payments.Execution;
using RabbitMQ.Client;

namespace PayCore.Infrastructure.Messaging;

public sealed class RabbitMqPublisher : IExecutionMessagePublisher, IAsyncDisposable
{
    private readonly RabbitMqOptions _options;
    private readonly ConnectionFactory _connectionFactory;
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;
    private bool _disposed;

    public RabbitMqPublisher(RabbitMqOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _connectionFactory = new ConnectionFactory
        {
            HostName = options.Host,
            Port = options.Port,
            UserName = options.Username,
            Password = options.Password,
            AutomaticRecoveryEnabled = true,
            TopologyRecoveryEnabled = true
        };
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken ct)
    {
        if (_connection is not { IsOpen: true })
        {
            if (_connection is not null)
            {
                await _connection.DisposeAsync();
            }

            _connection = await _connectionFactory.CreateConnectionAsync(ct);
        }

        if (_channel is not { IsOpen: true })
        {
            if (_channel is not null)
            {
                await _channel.DisposeAsync();
            }

            CreateChannelOptions channelOptions = new(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true);
            _channel = await _connection.CreateChannelAsync(channelOptions, ct);
            await RabbitMqTopology.DeclareAsync(_channel, _options, ct);
        }

        return _channel;
    }

    public async Task PublishAsync(
        string eventType,
        string routingKey,
        string payloadJson,
        Guid messageId,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadJson);
        ArgumentOutOfRangeException.ThrowIfEqual(messageId, Guid.Empty);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _channelLock.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            IChannel channel = await GetChannelAsync(ct);

            BasicProperties properties = new()
            {
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                MessageId = messageId.ToString("D"),
                Type = eventType
            };

            await channel.BasicPublishAsync(
                _options.Exchange,
                routingKey,
                mandatory: true,
                basicProperties: properties,
                body: Encoding.UTF8.GetBytes(payloadJson),
                cancellationToken: ct);
        }
        finally
        {
            _ = _channelLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await _channelLock.WaitAsync();
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_channel is not null)
            {
                await _channel.DisposeAsync();
                _channel = null;
            }

            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }
        }
        finally
        {
            _ = _channelLock.Release();
        }
    }
}
