using ConsultHub.Data;
using ConsultHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Hubs;

[Authorize]
public sealed class ConsultationHub : Hub
{
    private readonly IConsultationChatService _chatService;
    private readonly IChatPresenceTracker _presence;
    private readonly INotificationQueue _notificationQueue;
    private readonly ApplicationDbContext _context;

    public ConsultationHub(
        IConsultationChatService chatService,
        IChatPresenceTracker presence,
        INotificationQueue notificationQueue,
        ApplicationDbContext context)
    {
        _chatService = chatService;
        _presence = presence;
        _notificationQueue = notificationQueue;
        _context = context;
    }

    public static string GroupName(int sessionId) => $"session:{sessionId}";

    public static string UserGroupName(string userId) => $"user:{userId}";

    public override async Task OnConnectedAsync()
    {
        if (!string.IsNullOrEmpty(Context.UserIdentifier))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroupName(Context.UserIdentifier));
        }

        await base.OnConnectedAsync();
    }

    public async Task JoinSession(int sessionId)
    {
        var userId = Context.UserIdentifier ?? throw new HubException("Chưa xác thực người dùng.");
        var isAdmin = Context.User?.IsInRole("Admin") == true;

        if (!await _chatService.CanAccessSessionAsync(sessionId, userId, isAdmin))
        {
            throw new HubException("Bạn không có quyền truy cập phiên tư vấn này.");
        }

        var fullName = await _context.Users
            .Where(u => u.Id == userId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync() ?? Context.User?.Identity?.Name ?? "Thành viên";

        var group = GroupName(sessionId);
        await Groups.AddToGroupAsync(Context.ConnectionId, group);

        var onlineUsers = _presence.UserConnected(Context.ConnectionId, sessionId, userId, fullName);
        await Clients.Group(group).SendAsync("PresenceUpdated", onlineUsers);

        var readResult = await _chatService.MarkMessagesReadAsync(sessionId, userId, isAdmin);
        if (readResult.UpdatedCount > 0)
        {
            await Clients.OthersInGroup(group).SendAsync("MessagesRead", new
            {
                sessionId,
                readerUserId = userId,
                readResult.UpdatedCount,
                readResult.LastReadMessageId,
                readResult.ReadAtUtc
            });

            await _notificationQueue.EnqueueAsync(new UnreadSummarySyncJob(userId, isAdmin));
        }
    }

    public async Task<ChatSaveResult> SendMessage(int sessionId, string content, string? clientMessageId)
    {
        var userId = Context.UserIdentifier ?? throw new HubException("Chưa xác thực người dùng.");
        var isAdmin = Context.User?.IsInRole("Admin") == true;

        if (!_presence.TryConsumeRateLimit(userId))
        {
            throw new HubException("Bạn đang gửi tin nhắn quá nhanh, vui lòng thử lại sau vài giây.");
        }

        ChatSaveResult result;
        try
        {
            result = await _chatService.SaveMessageAsync(sessionId, userId, isAdmin, content, clientMessageId);
        }
        catch (Exception ex) when (ex is KeyNotFoundException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            throw new HubException(ex.Message);
        }

        var group = GroupName(sessionId);
        if (!result.IsDuplicate)
        {
            await Clients.Group(group).SendAsync("ReceiveMessage", result);
            if (result.StatusChangedTo != null)
            {
                await Clients.Group(group).SendAsync("SessionStatusChanged", new
                {
                    sessionId,
                    status = result.StatusChangedTo.Value.ToString()
                });
            }

            await _notificationQueue.EnqueueAsync(new ConsultationMessageSentJob(
                sessionId,
                userId,
                result.Message.SenderName,
                result.Message.Content,
                result.Message.SentAtUtc));
        }

        return result;
    }

    public async Task SendTyping(int sessionId, bool isTyping)
    {
        if (!_presence.TryGetConnectionInfo(Context.ConnectionId, out var joinedSessionId, out var userId, out var fullName)
            || joinedSessionId != sessionId)
        {
            return;
        }

        await Clients.OthersInGroup(GroupName(sessionId)).SendAsync("UserTyping", new
        {
            sessionId,
            userId,
            fullName,
            isTyping
        });
    }

    public async Task MarkAsRead(int sessionId)
    {
        var userId = Context.UserIdentifier ?? throw new HubException("Chưa xác thực người dùng.");
        var isAdmin = Context.User?.IsInRole("Admin") == true;

            var readResult = await _chatService.MarkMessagesReadAsync(sessionId, userId, isAdmin);
        if (readResult.UpdatedCount > 0)
        {
            await Clients.OthersInGroup(GroupName(sessionId)).SendAsync("MessagesRead", new
            {
                sessionId,
                readerUserId = userId,
                readResult.UpdatedCount,
                readResult.LastReadMessageId,
                readResult.ReadAtUtc
            });

            await _notificationQueue.EnqueueAsync(new UnreadSummarySyncJob(userId, isAdmin));
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var disconnected = _presence.UserDisconnected(Context.ConnectionId);
        if (disconnected.HasValue)
        {
            var (sessionId, remaining) = disconnected.Value;
            await Clients.Group(GroupName(sessionId)).SendAsync("PresenceUpdated", remaining);
        }

        await base.OnDisconnectedAsync(exception);
    }
}
