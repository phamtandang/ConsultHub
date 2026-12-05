using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace ConsultHub.Services;

public abstract record NotificationJob(string EventType, DateTime CreatedAtUtc);

public sealed record ConsultationBookedJob(
    int SessionId,
    string SessionCode,
    string Subject,
    string RequesterUserId,
    string RequesterName,
    string ExpertUserId,
    string ExpertEmail,
    string Description,
    bool IsUrgent,
    DateTime ScheduledAtUtc) : NotificationJob("NewSession", DateTime.UtcNow);

public sealed record ConsultationMessageSentJob(
    int SessionId,
    string SenderUserId,
    string SenderName,
    string Content,
    DateTime SentAtUtc) : NotificationJob("NewMessage", DateTime.UtcNow);

public sealed record ConsultationStatusChangedJob(
    int SessionId,
    string SessionCode,
    string Subject,
    string RecipientEmail,
    string RecipientUserId,
    string NewStatus) : NotificationJob("StatusChanged", DateTime.UtcNow);

public sealed record UnreadSummarySyncJob(
    string UserId,
    bool IsAdmin) : NotificationJob("UnreadSync", DateTime.UtcNow);

public sealed record NotificationEnvelope(
    string MessageId,
    string EventType,
    string RoutingKey,
    DateTime OccurredAtUtc,
    string PayloadJson)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static NotificationEnvelope Wrap(NotificationJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        var (routingKey, payloadJson) = job switch
        {
            ConsultationBookedJob booked => ("consultation.booked", JsonSerializer.Serialize(booked, JsonOptions)),
            ConsultationMessageSentJob msg => ("consultation.message.sent", JsonSerializer.Serialize(msg, JsonOptions)),
            ConsultationStatusChangedJob status => ("consultation.status.changed", JsonSerializer.Serialize(status, JsonOptions)),
            UnreadSummarySyncJob sync => ("consultation.unread.sync", JsonSerializer.Serialize(sync, JsonOptions)),
            _ => throw new NotSupportedException($"Unsupported notification job type: {job.GetType().Name}")
        };

        return new NotificationEnvelope(
            Guid.NewGuid().ToString("N"),
            job.EventType,
            routingKey,
            job.CreatedAtUtc,
            payloadJson);
    }

    public static NotificationJob? Unwrap(NotificationEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        return envelope.EventType switch
        {
            "NewSession" => JsonSerializer.Deserialize<ConsultationBookedJob>(envelope.PayloadJson, JsonOptions),
            "NewMessage" => JsonSerializer.Deserialize<ConsultationMessageSentJob>(envelope.PayloadJson, JsonOptions),
            "StatusChanged" => JsonSerializer.Deserialize<ConsultationStatusChangedJob>(envelope.PayloadJson, JsonOptions),
            "UnreadSync" => JsonSerializer.Deserialize<UnreadSummarySyncJob>(envelope.PayloadJson, JsonOptions),
            _ => null
        };
    }

    public byte[] ToUtf8Bytes() => JsonSerializer.SerializeToUtf8Bytes(this, JsonOptions);

    public static NotificationEnvelope? FromUtf8Bytes(ReadOnlySpan<byte> utf8Bytes)
        => JsonSerializer.Deserialize<NotificationEnvelope>(utf8Bytes, JsonOptions);
}

public sealed record NotificationQueueMetrics(
    long EnqueuedCount,
    long ProcessedCount,
    long FailedCount,
    int PendingCount,
    double LastProcessedMs,
    string ActiveProvider = "InMemoryChannel",
    string Endpoint = "in-process");

public interface INotificationQueue
{
    Task<bool> InitializeBrokerAsync(CancellationToken ct = default);
    ValueTask EnqueueAsync(NotificationJob job, CancellationToken ct = default);
    IAsyncEnumerable<NotificationJob> DequeueAllAsync(CancellationToken ct);
    Task<bool> TryAttachConsumerAsync(Func<NotificationJob, CancellationToken, Task<bool>> handler, CancellationToken ct);
    NotificationQueueMetrics GetMetrics();
    void RecordProcessed(double elapsedMs);
    void RecordFailed();
}

/// <summary>
/// Bounded in-process message queue backed by System.Threading.Channels.
/// Used standalone in tests or as automatic fallback when RabbitMQ is unavailable.
/// </summary>
public sealed class ChannelNotificationQueue : INotificationQueue
{
    private readonly Channel<NotificationJob> _channel;
    private long _enqueuedCount;
    private long _processedCount;
    private long _failedCount;
    private int _pendingCount;
    private double _lastProcessedMs;

    public ChannelNotificationQueue(int capacity = 1000)
    {
        var options = new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        };
        _channel = Channel.CreateBounded<NotificationJob>(options);
    }

    public Task<bool> InitializeBrokerAsync(CancellationToken ct = default) => Task.FromResult(false);

    public async ValueTask EnqueueAsync(NotificationJob job, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        await _channel.Writer.WriteAsync(job, ct);
        Interlocked.Increment(ref _enqueuedCount);
        Interlocked.Increment(ref _pendingCount);
    }

    public IAsyncEnumerable<NotificationJob> DequeueAllAsync(CancellationToken ct)
        => _channel.Reader.ReadAllAsync(ct);

    public Task<bool> TryAttachConsumerAsync(Func<NotificationJob, CancellationToken, Task<bool>> handler, CancellationToken ct)
        => Task.FromResult(false);

    public void RecordProcessed(double elapsedMs)
    {
        Interlocked.Decrement(ref _pendingCount);
        Interlocked.Increment(ref _processedCount);
        Volatile.Write(ref _lastProcessedMs, Math.Round(elapsedMs, 2));
    }

    public void RecordFailed()
    {
        Interlocked.Decrement(ref _pendingCount);
        Interlocked.Increment(ref _failedCount);
    }

    public NotificationQueueMetrics GetMetrics()
    {
        var pending = Math.Max(0, Volatile.Read(ref _pendingCount));
        return new NotificationQueueMetrics(
            Interlocked.Read(ref _enqueuedCount),
            Interlocked.Read(ref _processedCount),
            Interlocked.Read(ref _failedCount),
            pending,
            Volatile.Read(ref _lastProcessedMs),
            "InMemoryChannel",
            "in-process");
    }
}

/// <summary>
/// Production-ready notification queue using RabbitMQ (Topic Exchange + DLX/DLQ + Persistent Delivery)
/// with graceful Auto fallback to ChannelNotificationQueue when Docker/RabbitMQ is not running.
/// </summary>
public sealed class HybridNotificationQueue : INotificationQueue, IAsyncDisposable
{
    private readonly MessagingOptions _options;
    private readonly ILogger<HybridNotificationQueue> _logger;
    private readonly ChannelNotificationQueue _fallback = new();
    private readonly SemaphoreSlim _publishLock = new(1, 1);

    private IConnection? _connection;
    private IChannel? _publishChannel;
    private IChannel? _consumeChannel;
    private volatile bool _useRabbitMq;
    private string _activeProvider = "InMemoryChannel";
    private string _endpoint = "in-process";

    private long _enqueuedCount;
    private long _processedCount;
    private long _failedCount;
    private int _pendingCount;
    private double _lastProcessedMs;

    public HybridNotificationQueue(
        IOptions<MessagingOptions> options,
        ILogger<HybridNotificationQueue> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task<bool> InitializeBrokerAsync(CancellationToken ct = default)
    {
        if (string.Equals(_options.Provider, "InMemory", StringComparison.OrdinalIgnoreCase))
        {
            _useRabbitMq = false;
            _activeProvider = "InMemoryChannel";
            _endpoint = "in-process";
            return false;
        }

        var rmq = _options.RabbitMQ;
        var isRequired = string.Equals(_options.Provider, "RabbitMQ", StringComparison.OrdinalIgnoreCase);
        var maxAttempts = isRequired ? 6 : 1;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                var factory = new ConnectionFactory
                {
                    HostName = rmq.HostName,
                    Port = rmq.Port,
                    UserName = rmq.UserName,
                    Password = rmq.Password,
                    VirtualHost = rmq.VirtualHost,
                    AutomaticRecoveryEnabled = true,
                    RequestedConnectionTimeout = TimeSpan.FromSeconds(isRequired ? 5 : 2)
                };

                _connection = await factory.CreateConnectionAsync(ct);
                _publishChannel = await _connection.CreateChannelAsync(cancellationToken: ct);
                _consumeChannel = await _connection.CreateChannelAsync(cancellationToken: ct);

                await DeclareTopologyAsync(_publishChannel, rmq, ct);

                _useRabbitMq = true;
                _activeProvider = "RabbitMQ";
                _endpoint = $"{rmq.HostName}:{rmq.Port}/{rmq.QueueName}";

                _logger.LogInformation(
                    "Connected to RabbitMQ at {Host}:{Port} (Exchange={Exchange}, Queue={Queue}, DLQ={Dlq}).",
                    rmq.HostName, rmq.Port, rmq.ExchangeName, rmq.QueueName, rmq.DeadLetterQueueName);
                return true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                _logger.LogWarning(
                    ex,
                    "Waiting for RabbitMQ at {Host}:{Port} (attempt {Attempt}/{Max})...",
                    rmq.HostName, rmq.Port, attempt, maxAttempts);
                await Task.Delay(1500, ct);
            }
            catch (Exception ex)
            {
                await DisposeBrokerConnectionsAsync();
                _useRabbitMq = false;
                _activeProvider = "InMemoryChannel (Fallback)";
                _endpoint = "in-process";

                if (isRequired)
                {
                    _logger.LogError(ex, "RabbitMQ is required by Messaging:Provider=RabbitMQ but could not connect to {Host}:{Port}.", rmq.HostName, rmq.Port);
                }
                else
                {
                    _logger.LogWarning(
                        "RabbitMQ unavailable at {Host}:{Port} ({Message}). Auto-falling back to in-memory Channel queue.",
                        rmq.HostName, rmq.Port, ex.Message);
                }
                return false;
            }
        }

        return false;
    }

    private static async Task DeclareTopologyAsync(IChannel ch, RabbitMqOptions rmq, CancellationToken ct)
    {
        const string deadLetterRoutingKey = "notification.dead";

        await ch.ExchangeDeclareAsync(rmq.ExchangeName, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
        await ch.ExchangeDeclareAsync(rmq.DeadLetterExchangeName, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: ct);

        await ch.QueueDeclareAsync(rmq.DeadLetterQueueName, durable: true, exclusive: false, autoDelete: false, arguments: null, cancellationToken: ct);
        await ch.QueueBindAsync(rmq.DeadLetterQueueName, rmq.DeadLetterExchangeName, deadLetterRoutingKey, cancellationToken: ct);

        var queueArgs = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = rmq.DeadLetterExchangeName,
            ["x-dead-letter-routing-key"] = deadLetterRoutingKey
        };

        await ch.QueueDeclareAsync(rmq.QueueName, durable: true, exclusive: false, autoDelete: false, arguments: queueArgs, cancellationToken: ct);
        await ch.QueueBindAsync(rmq.QueueName, rmq.ExchangeName, "consultation.#", cancellationToken: ct);
    }

    public async ValueTask EnqueueAsync(NotificationJob job, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (_useRabbitMq && _publishChannel is { IsOpen: true })
        {
            var envelope = NotificationEnvelope.Wrap(job);
            var body = envelope.ToUtf8Bytes();
            var props = new BasicProperties
            {
                Persistent = true,
                MessageId = envelope.MessageId,
                Type = envelope.EventType,
                ContentType = "application/json",
                Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            };

            await _publishLock.WaitAsync(ct);
            try
            {
                await _publishChannel.BasicPublishAsync(
                    exchange: _options.RabbitMQ.ExchangeName,
                    routingKey: envelope.RoutingKey,
                    mandatory: false,
                    basicProperties: props,
                    body: body,
                    cancellationToken: ct);

                Interlocked.Increment(ref _enqueuedCount);
                Interlocked.Increment(ref _pendingCount);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "RabbitMQ publish failed; routing notification to in-memory fallback.");
            }
            finally
            {
                _publishLock.Release();
            }
        }

        await _fallback.EnqueueAsync(job, ct);
    }

    public IAsyncEnumerable<NotificationJob> DequeueAllAsync(CancellationToken ct)
        => _fallback.DequeueAllAsync(ct);

    public async Task<bool> TryAttachConsumerAsync(
        Func<NotificationJob, CancellationToken, Task<bool>> handler,
        CancellationToken ct)
    {
        if (!_useRabbitMq || _consumeChannel is not { IsOpen: true })
        {
            return false;
        }

        var rmq = _options.RabbitMQ;
        await _consumeChannel.BasicQosAsync(prefetchSize: 0, prefetchCount: rmq.PrefetchCount, global: false, cancellationToken: ct);

        var consumer = new AsyncEventingBasicConsumer(_consumeChannel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            NotificationJob? job = null;
            try
            {
                var envelope = NotificationEnvelope.FromUtf8Bytes(ea.Body.Span);
                if (envelope != null)
                {
                    job = NotificationEnvelope.Unwrap(envelope);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Malformed RabbitMQ notification payload (deliveryTag={Tag}); dead-lettering.", ea.DeliveryTag);
            }

            if (job == null)
            {
                RecordFailed();
                await _consumeChannel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: ct);
                return;
            }

            var handled = await handler(job, ct);
            if (handled)
            {
                await _consumeChannel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ct);
            }
            else
            {
                await _consumeChannel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: ct);
            }
        };

        await _consumeChannel.BasicConsumeAsync(
            queue: rmq.QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: ct);

        return true;
    }

    public void RecordProcessed(double elapsedMs)
    {
        if (_useRabbitMq)
        {
            Interlocked.Decrement(ref _pendingCount);
            Interlocked.Increment(ref _processedCount);
            Volatile.Write(ref _lastProcessedMs, Math.Round(elapsedMs, 2));
        }
        else
        {
            _fallback.RecordProcessed(elapsedMs);
        }
    }

    public void RecordFailed()
    {
        if (_useRabbitMq)
        {
            Interlocked.Decrement(ref _pendingCount);
            Interlocked.Increment(ref _failedCount);
        }
        else
        {
            _fallback.RecordFailed();
        }
    }

    public NotificationQueueMetrics GetMetrics()
    {
        if (_useRabbitMq)
        {
            var fb = _fallback.GetMetrics();
            var pending = Math.Max(0, Volatile.Read(ref _pendingCount)) + fb.PendingCount;
            return new NotificationQueueMetrics(
                Interlocked.Read(ref _enqueuedCount) + fb.EnqueuedCount,
                Interlocked.Read(ref _processedCount) + fb.ProcessedCount,
                Interlocked.Read(ref _failedCount) + fb.FailedCount,
                pending,
                Volatile.Read(ref _lastProcessedMs),
                _activeProvider,
                _endpoint);
        }

        var inner = _fallback.GetMetrics();
        return inner with
        {
            ActiveProvider = _activeProvider,
            Endpoint = _endpoint
        };
    }

    private async Task DisposeBrokerConnectionsAsync()
    {
        try
        {
            if (_consumeChannel != null) await _consumeChannel.DisposeAsync();
        }
        catch { /* ignore shutdown errors */ }
        try
        {
            if (_publishChannel != null) await _publishChannel.DisposeAsync();
        }
        catch { /* ignore shutdown errors */ }
        try
        {
            if (_connection != null) await _connection.DisposeAsync();
        }
        catch { /* ignore shutdown errors */ }

        _consumeChannel = null;
        _publishChannel = null;
        _connection = null;
    }

    public async ValueTask DisposeAsync()
    {
        await DisposeBrokerConnectionsAsync();
        _publishLock.Dispose();
    }
}
