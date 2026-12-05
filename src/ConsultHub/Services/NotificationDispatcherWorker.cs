using System.Diagnostics;
using ConsultHub.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace ConsultHub.Services;

/// <summary>
/// Background consumer worker that initializes RabbitMQ (with Auto fallback to Channel)
/// and dispatches queued notifications (email simulation + SignalR push + unread sync) with retries.
/// </summary>
public sealed class NotificationDispatcherWorker : BackgroundService
{
    private readonly INotificationQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHubContext<ConsultationHub> _hubContext;
    private readonly INotificationService _notificationService;
    private readonly ILogger<NotificationDispatcherWorker> _logger;

    public NotificationDispatcherWorker(
        INotificationQueue queue,
        IServiceScopeFactory scopeFactory,
        IHubContext<ConsultationHub> hubContext,
        INotificationService notificationService,
        ILogger<NotificationDispatcherWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _hubContext = hubContext;
        _notificationService = notificationService;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var brokerReady = await _queue.InitializeBrokerAsync(stoppingToken);
            if (brokerReady)
            {
                await _queue.TryAttachConsumerAsync(ProcessWithRetryAsync, stoppingToken);
            }

            // Always drain the in-memory channel (either primary or runtime fallback)
            await foreach (var job in _queue.DequeueAllAsync(stoppingToken))
            {
                await ProcessWithRetryAsync(job, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful host shutdown
        }
    }

    private async Task<bool> ProcessWithRetryAsync(NotificationJob job, CancellationToken ct)
    {
        const int maxAttempts = 3;
        var delaysMs = new[] { 100, 300 };
        var sw = Stopwatch.StartNew();

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await DispatchAsync(job, ct);
                sw.Stop();
                _queue.RecordProcessed(sw.Elapsed.TotalMilliseconds);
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
                    "Notification dispatch failed (attempt {Attempt}/{Max}, type={EventType}); retrying...",
                    attempt, maxAttempts, job.EventType);
                await Task.Delay(delaysMs[attempt - 1], ct);
            }
            catch (Exception ex)
            {
                sw.Stop();
                _queue.RecordFailed();
                _logger.LogError(
                    ex,
                    "Notification job exhausted retries and moved to dead-letter queue/log (type={EventType}).",
                    job.EventType);
                return false;
            }
        }

        return false;
    }

    private async Task DispatchAsync(NotificationJob job, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var chatService = scope.ServiceProvider.GetRequiredService<IConsultationChatService>();

        switch (job)
        {
            case ConsultationBookedJob booked:
            {
                await _notificationService.SendEmailNotificationAsync(
                    booked.ExpertEmail,
                    $"[ConsultHub] Lịch tư vấn mới ({booked.SessionCode})",
                    $"Người dùng {booked.RequesterName} đã đặt lịch tư vấn chủ đề '{booked.Subject}' (Hẹn lúc {booked.ScheduledAtUtc.ToLocalTime():dd/MM/yyyy HH:mm}).");

                var notifications = await chatService.BuildRecipientNotificationsAsync(
                    booked.SessionId,
                    booked.RequesterUserId,
                    booked.RequesterName,
                    booked.Description,
                    booked.CreatedAtUtc,
                    "NewSession");

                foreach (var (recipientId, evt) in notifications)
                {
                    await _hubContext.Clients.Group(ConsultationHub.UserGroupName(recipientId))
                        .SendAsync("ReceiveRoomNotification", evt, ct);
                }
                break;
            }

            case ConsultationMessageSentJob msg:
            {
                var notifications = await chatService.BuildRecipientNotificationsAsync(
                    msg.SessionId,
                    msg.SenderUserId,
                    msg.SenderName,
                    msg.Content,
                    msg.SentAtUtc,
                    "NewMessage");

                foreach (var (recipientId, evt) in notifications)
                {
                    await _hubContext.Clients.Group(ConsultationHub.UserGroupName(recipientId))
                        .SendAsync("ReceiveRoomNotification", evt, ct);
                }
                break;
            }

            case ConsultationStatusChangedJob statusChanged:
            {
                await _notificationService.SendEmailNotificationAsync(
                    statusChanged.RecipientEmail,
                    $"[ConsultHub] Cập nhật trạng thái phiên {statusChanged.SessionCode}",
                    $"Phiên tư vấn '{statusChanged.Subject}' đã được cập nhật sang trạng thái: {statusChanged.NewStatus}.");

                var summary = await chatService.GetUnreadSummaryAsync(statusChanged.RecipientUserId, isAdmin: false);
                await _hubContext.Clients.Group(ConsultationHub.UserGroupName(statusChanged.RecipientUserId))
                    .SendAsync("UnreadSummaryUpdated", summary, ct);
                break;
            }

            case UnreadSummarySyncJob sync:
            {
                var summary = await chatService.GetUnreadSummaryAsync(sync.UserId, sync.IsAdmin);
                await _hubContext.Clients.Group(ConsultationHub.UserGroupName(sync.UserId))
                    .SendAsync("UnreadSummaryUpdated", summary, ct);
                break;
            }
        }
    }
}
