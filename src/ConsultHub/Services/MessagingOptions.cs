namespace ConsultHub.Services;

public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>
    /// Supported values: Auto | RabbitMQ | InMemory
    /// </summary>
    public string Provider { get; set; } = "Auto";

    public RabbitMqOptions RabbitMQ { get; set; } = new();
}

public sealed class RabbitMqOptions
{
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "consulthub";
    public string Password { get; set; } = "consulthub_dev_password";
    public string VirtualHost { get; set; } = "/";
    public string ExchangeName { get; set; } = "consulthub.notifications";
    public string QueueName { get; set; } = "consulthub.notifications.dispatch";
    public string DeadLetterExchangeName { get; set; } = "consulthub.notifications.dlx";
    public string DeadLetterQueueName { get; set; } = "consulthub.notifications.dlq";
    public ushort PrefetchCount { get; set; } = 10;
    public string ManagementUrl { get; set; } = "http://localhost:15672";
}

public sealed record InfrastructureStatus(
    string DatabaseProvider,
    string CacheProvider,
    string SignalRBackplane,
    string ConfiguredMessagingProvider,
    string RabbitMqManagementUrl);
