namespace ConsultHub.Services;

public record NotificationRecord(
    string RecipientEmail,
    string Subject,
    string Body,
    DateTime SentAtUtc);

public interface INotificationService
{
    Task SendEmailNotificationAsync(string recipientEmail, string subject, string body);
    IReadOnlyList<NotificationRecord> GetRecentNotifications(int count = 20);
}

public class NotificationService : INotificationService
{
    private readonly ILogger<NotificationService> _logger;
    private static readonly List<NotificationRecord> RecentLogs = new();
    private static readonly object SyncLock = new();

    public NotificationService(ILogger<NotificationService> logger)
    {
        _logger = logger;
    }

    public Task SendEmailNotificationAsync(string recipientEmail, string subject, string body)
    {
        var record = new NotificationRecord(recipientEmail, subject, body, DateTime.UtcNow);

        lock (SyncLock)
        {
            RecentLogs.Insert(0, record);
            if (RecentLogs.Count > 50)
            {
                RecentLogs.RemoveRange(50, RecentLogs.Count - 50);
            }
        }

        _logger.LogInformation(
            "[EMAIL SIMULATION] To: {Email} | Subject: {Subject} | Body: {Body}",
            recipientEmail, subject, body);

        return Task.CompletedTask;
    }

    public IReadOnlyList<NotificationRecord> GetRecentNotifications(int count = 20)
    {
        lock (SyncLock)
        {
            return RecentLogs.Take(count).ToList();
        }
    }
}
