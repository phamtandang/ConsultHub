using System.Diagnostics;
using ConsultHub.Data;
using ConsultHub.Models.Entities;
using ConsultHub.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Services;

public sealed record ChatMessageDto(
    int Id,
    int SessionId,
    string SenderId,
    string SenderName,
    string Content,
    DateTime SentAtUtc,
    bool IsRead,
    DateTime? ReadAtUtc,
    string? ClientMessageId);

public sealed record ChatSaveResult(
    ChatMessageDto Message,
    bool IsDuplicate,
    ConsultationStatus? StatusChangedTo,
    double ServerSaveMs);

public sealed record ChatHistoryPageDto(
    IReadOnlyList<ChatMessageDto> Messages,
    bool HasMore,
    int? NextBeforeId);

public sealed record MarkReadResult(
    int UpdatedCount,
    int? LastReadMessageId,
    DateTime ReadAtUtc);

public sealed record ChatNotificationItemDto(
    int SessionId,
    string SessionCode,
    string Subject,
    string CounterpartyName,
    string Status,
    bool IsUrgent,
    int UnreadCount,
    string? LastMessagePreview,
    string? LastSenderName,
    DateTime LastActivityUtc);

public sealed record UnreadSummaryDto(
    int TotalUnreadMessages,
    int UnreadRoomCount,
    int WaitingRoomCount,
    IReadOnlyList<ChatNotificationItemDto> Items);

public sealed record ChatRoomNotificationEvent(
    int SessionId,
    string SessionCode,
    string Subject,
    string SenderId,
    string SenderName,
    string Preview,
    string Status,
    bool IsUrgent,
    DateTime SentAtUtc,
    int RoomUnreadCount,
    int TotalUnreadMessages,
    int WaitingRoomCount,
    string EventType);

public interface IConsultationChatService
{
    Task<bool> CanAccessSessionAsync(int sessionId, string userId, bool isAdmin);
    Task<ChatSaveResult> SaveMessageAsync(int sessionId, string senderId, bool isAdmin, string content, string? clientMessageId);
    Task<ChatHistoryPageDto> GetHistoryPageAsync(int sessionId, string userId, bool isAdmin, int? beforeId, int take = 30);
    Task<MarkReadResult> MarkMessagesReadAsync(int sessionId, string readerUserId, bool isAdmin);
    Task<IReadOnlyList<ConsultationListItemViewModel>> GetRoomListAsync(
        string userId,
        bool isAdmin,
        bool isExpert,
        ConsultationStatus? status = null,
        string? search = null,
        bool unreadOnly = false);
    Task<UnreadSummaryDto> GetUnreadSummaryAsync(string userId, bool isAdmin);
    Task<IReadOnlyList<(string RecipientUserId, ChatRoomNotificationEvent Event)>> BuildRecipientNotificationsAsync(
        int sessionId,
        string senderId,
        string senderName,
        string messageContent,
        DateTime sentAtUtc,
        string eventType);
    Task<ExpertDashboardViewModel> GetExpertDashboardAsync(string userId, bool isAdmin, DateOnly? weekStart = null);
}

public sealed class ConsultationChatService : IConsultationChatService
{
    private readonly ApplicationDbContext _context;
    private readonly ICacheService _cache;

    public ConsultationChatService(ApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<bool> CanAccessSessionAsync(int sessionId, string userId, bool isAdmin)
    {
        var sessionAccess = await _context.ConsultationSessions
            .Where(s => s.Id == sessionId)
            .Select(s => new
            {
                s.UserId,
                ExpertUserId = s.ExpertProfile.UserId
            })
            .AsNoTracking()
            .FirstOrDefaultAsync();

        if (sessionAccess == null)
        {
            return false;
        }

        return isAdmin || sessionAccess.UserId == userId || sessionAccess.ExpertUserId == userId;
    }

    public async Task<ChatSaveResult> SaveMessageAsync(
        int sessionId,
        string senderId,
        bool isAdmin,
        string content,
        string? clientMessageId)
    {
        var sw = Stopwatch.StartNew();

        var session = await _context.ConsultationSessions
            .Include(s => s.ExpertProfile)
            .FirstOrDefaultAsync(s => s.Id == sessionId);

        if (session == null)
        {
            throw new KeyNotFoundException("Không tìm thấy phiên tư vấn.");
        }

        if (!(isAdmin || session.UserId == senderId || session.ExpertProfile.UserId == senderId))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền truy cập phiên tư vấn này.");
        }

        if (session.Status == ConsultationStatus.Cancelled)
        {
            throw new InvalidOperationException("Phiên tư vấn đã bị hủy, không thể gửi tin nhắn.");
        }

        var normalizedContent = content?.Trim() ?? string.Empty;
        if (normalizedContent.Length == 0 || normalizedContent.Length > 2000)
        {
            throw new ArgumentException("Nội dung tin nhắn không hợp lệ (1–2000 ký tự).");
        }

        var normalizedClientId = string.IsNullOrWhiteSpace(clientMessageId)
            ? null
            : clientMessageId.Trim();
        if (normalizedClientId is { Length: > 64 })
        {
            normalizedClientId = normalizedClientId[..64];
        }

        // Fast idempotency check
        if (normalizedClientId != null)
        {
            var existing = await LoadMessageDtoAsync(sessionId, normalizedClientId);
            if (existing != null)
            {
                sw.Stop();
                return new ChatSaveResult(existing, true, null, Math.Round(sw.Elapsed.TotalMilliseconds, 3));
            }
        }

        var now = DateTime.UtcNow;
        var entity = new ConsultationMessage
        {
            SessionId = session.Id,
            SenderId = senderId,
            Content = normalizedContent,
            SentAt = now,
            IsRead = false,
            ClientMessageId = normalizedClientId
        };

        _context.ConsultationMessages.Add(entity);

        ConsultationStatus? statusChangedTo = null;
        if (session.Status == ConsultationStatus.Pending && session.ExpertProfile.UserId == senderId)
        {
            session.Status = ConsultationStatus.InProgress;
            statusChangedTo = ConsultationStatus.InProgress;
        }
        session.UpdatedAt = now;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException) when (normalizedClientId != null)
        {
            // Concurrent duplicate ClientMessageId hit the unique index
            _context.ChangeTracker.Clear();
            var existing = await LoadMessageDtoAsync(sessionId, normalizedClientId);
            if (existing != null)
            {
                sw.Stop();
                return new ChatSaveResult(existing, true, null, Math.Round(sw.Elapsed.TotalMilliseconds, 3));
            }
            throw;
        }

        if (statusChangedTo != null)
        {
            await _cache.InvalidateDomainCachesAsync();
        }

        var senderName = await _context.Users
            .Where(u => u.Id == senderId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync() ?? "Thành viên";

        sw.Stop();
        var dto = new ChatMessageDto(
            entity.Id,
            entity.SessionId,
            entity.SenderId,
            senderName,
            entity.Content,
            entity.SentAt,
            entity.IsRead,
            entity.ReadAt,
            entity.ClientMessageId);

        return new ChatSaveResult(dto, false, statusChangedTo, Math.Round(sw.Elapsed.TotalMilliseconds, 3));
    }

    public async Task<ChatHistoryPageDto> GetHistoryPageAsync(
        int sessionId,
        string userId,
        bool isAdmin,
        int? beforeId,
        int take = 30)
    {
        if (!await CanAccessSessionAsync(sessionId, userId, isAdmin))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền truy cập phiên tư vấn này.");
        }

        var clampedTake = Math.Clamp(take, 1, 50);

        var query = _context.ConsultationMessages
            .Where(m => m.SessionId == sessionId);

        if (beforeId.HasValue)
        {
            query = query.Where(m => m.Id < beforeId.Value);
        }

        var rows = await query
            .OrderByDescending(m => m.Id)
            .Take(clampedTake + 1)
            .Select(m => new ChatMessageDto(
                m.Id,
                m.SessionId,
                m.SenderId,
                m.Sender.FullName,
                m.Content,
                m.SentAt,
                m.IsRead,
                m.ReadAt,
                m.ClientMessageId))
            .AsNoTracking()
            .ToListAsync();

        var hasMore = rows.Count > clampedTake;
        if (hasMore)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        rows.Reverse();
        var nextBeforeId = hasMore && rows.Count > 0 ? rows[0].Id : (int?)null;

        return new ChatHistoryPageDto(rows, hasMore, nextBeforeId);
    }

    public async Task<MarkReadResult> MarkMessagesReadAsync(int sessionId, string readerUserId, bool isAdmin)
    {
        if (!await CanAccessSessionAsync(sessionId, readerUserId, isAdmin))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền truy cập phiên tư vấn này.");
        }

        var now = DateTime.UtcNow;
        var unreadIds = await _context.ConsultationMessages
            .Where(m => m.SessionId == sessionId && m.SenderId != readerUserId && !m.IsRead)
            .Select(m => m.Id)
            .ToListAsync();

        if (unreadIds.Count == 0)
        {
            return new MarkReadResult(0, null, now);
        }

        var updated = await _context.ConsultationMessages
            .Where(m => unreadIds.Contains(m.Id))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.IsRead, true)
                .SetProperty(m => m.ReadAt, now));

        return new MarkReadResult(updated, unreadIds.Max(), now);
    }

    public async Task<IReadOnlyList<ConsultationListItemViewModel>> GetRoomListAsync(
        string userId,
        bool isAdmin,
        bool isExpert,
        ConsultationStatus? status = null,
        string? search = null,
        bool unreadOnly = false)
    {
        var query = _context.ConsultationSessions.AsQueryable();

        if (!isAdmin)
        {
            query = isExpert
                ? query.Where(s => s.UserId == userId || s.ExpertProfile.UserId == userId)
                : query.Where(s => s.UserId == userId || s.ExpertProfile.UserId == userId);
        }

        if (status.HasValue)
        {
            query = query.Where(s => s.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(s =>
                s.Code.ToLower().Contains(term) ||
                s.Subject.ToLower().Contains(term) ||
                s.User.FullName.ToLower().Contains(term) ||
                s.ExpertProfile.User.FullName.ToLower().Contains(term));
        }

        var rows = await query
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.Subject,
                CategoryName = s.Category.Name,
                OwnerUserId = s.UserId,
                UserFullName = s.User.FullName,
                ExpertUserId = s.ExpertProfile.UserId,
                ExpertFullName = s.ExpertProfile.User.FullName,
                s.ScheduledAt,
                s.UpdatedAt,
                s.Status,
                s.IsUrgent,
                MessageCount = s.Messages.Count,
                UnreadCount = s.Status == ConsultationStatus.Cancelled
                    ? 0
                    : s.Messages.Count(m => !m.IsRead && m.SenderId != userId)
            })
            .AsNoTracking()
            .ToListAsync();

        if (unreadOnly)
        {
            rows = rows.Where(r => r.UnreadCount > 0).ToList();
        }

        var sessionIds = rows.Select(r => r.Id).ToList();
        var latestBySession = new Dictionary<int, (string Content, string SenderName, DateTime SentAt)>();

        if (sessionIds.Count > 0)
        {
            // Fetch latest message id per session safely without SQLite correlated subquery issues
            var latestIds = await _context.ConsultationMessages
                .Where(m => sessionIds.Contains(m.SessionId))
                .GroupBy(m => m.SessionId)
                .Select(g => g.Max(m => m.Id))
                .ToListAsync();

            if (latestIds.Count > 0)
            {
                var latestMsgs = await _context.ConsultationMessages
                    .Where(m => latestIds.Contains(m.Id))
                    .Select(m => new
                    {
                        m.SessionId,
                        m.Content,
                        SenderName = m.Sender.FullName,
                        m.SentAt
                    })
                    .AsNoTracking()
                    .ToListAsync();

                foreach (var msg in latestMsgs)
                {
                    latestBySession[msg.SessionId] = (msg.Content, msg.SenderName, msg.SentAt);
                }
            }
        }

        return rows
            .Select(r =>
            {
                var isCurrentExpert = r.ExpertUserId == userId;
                var counterparty = r.OwnerUserId == userId ? r.ExpertFullName : r.UserFullName;
                latestBySession.TryGetValue(r.Id, out var latest);
                var lastActivity = latest.SentAt != default && latest.SentAt > r.UpdatedAt
                    ? latest.SentAt
                    : r.UpdatedAt;

                return new ConsultationListItemViewModel
                {
                    Id = r.Id,
                    Code = r.Code,
                    Subject = r.Subject,
                    CategoryName = r.CategoryName,
                    UserFullName = r.UserFullName,
                    ExpertFullName = r.ExpertFullName,
                    CounterpartyName = counterparty,
                    LastMessagePreview = TruncatePreview(latest.Content),
                    LastMessageSenderName = latest.SenderName,
                    ScheduledAt = r.ScheduledAt,
                    UpdatedAt = lastActivity,
                    Status = r.Status,
                    IsUrgent = r.IsUrgent,
                    IsCurrentUserExpert = isCurrentExpert,
                    MessageCount = r.MessageCount,
                    UnreadCount = r.UnreadCount
                };
            })
            .OrderByDescending(r => r.UnreadCount > 0)
            .ThenByDescending(r => r.Status == ConsultationStatus.Pending || r.Status == ConsultationStatus.InProgress)
            .ThenByDescending(r => r.IsUrgent)
            .ThenByDescending(r => r.UpdatedAt)
            .ToList();
    }

    public async Task<UnreadSummaryDto> GetUnreadSummaryAsync(string userId, bool isAdmin)
    {
        var rooms = await GetRoomListAsync(userId, isAdmin, isExpert: false);
        var activeRooms = rooms.Where(r => r.Status != ConsultationStatus.Cancelled).ToList();

        var totalUnread = activeRooms.Sum(r => r.UnreadCount);
        var unreadRooms = activeRooms.Count(r => r.UnreadCount > 0);
        var waitingRooms = activeRooms.Count(r => r.Status == ConsultationStatus.Pending);

        var items = activeRooms
            .Where(r => r.UnreadCount > 0 || r.Status == ConsultationStatus.Pending)
            .Take(10)
            .Select(r => new ChatNotificationItemDto(
                r.Id,
                r.Code,
                r.Subject,
                r.CounterpartyName,
                r.Status.ToString(),
                r.IsUrgent,
                r.UnreadCount,
                r.LastMessagePreview,
                r.LastMessageSenderName,
                r.UpdatedAt))
            .ToList();

        return new UnreadSummaryDto(totalUnread, unreadRooms, waitingRooms, items);
    }

    public async Task<IReadOnlyList<(string RecipientUserId, ChatRoomNotificationEvent Event)>> BuildRecipientNotificationsAsync(
        int sessionId,
        string senderId,
        string senderName,
        string messageContent,
        DateTime sentAtUtc,
        string eventType)
    {
        var session = await _context.ConsultationSessions
            .Where(s => s.Id == sessionId)
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.Subject,
                s.Status,
                s.IsUrgent,
                OwnerUserId = s.UserId,
                ExpertUserId = s.ExpertProfile.UserId
            })
            .AsNoTracking()
            .FirstOrDefaultAsync();

        if (session == null)
        {
            return Array.Empty<(string, ChatRoomNotificationEvent)>();
        }

        var recipients = new HashSet<string>(StringComparer.Ordinal);
        if (senderId == session.OwnerUserId)
        {
            recipients.Add(session.ExpertUserId);
        }
        else if (senderId == session.ExpertUserId)
        {
            recipients.Add(session.OwnerUserId);
        }
        else
        {
            recipients.Add(session.OwnerUserId);
            recipients.Add(session.ExpertUserId);
        }
        recipients.Remove(senderId);

        var preview = TruncatePreview(messageContent) ?? string.Empty;
        var results = new List<(string, ChatRoomNotificationEvent)>(recipients.Count);

        foreach (var recipientId in recipients)
        {
            var summary = await GetUnreadSummaryAsync(recipientId, isAdmin: false);
            var roomUnread = await _context.ConsultationMessages
                .CountAsync(m => m.SessionId == sessionId && !m.IsRead && m.SenderId != recipientId);

            var evt = new ChatRoomNotificationEvent(
                session.Id,
                session.Code,
                session.Subject,
                senderId,
                senderName,
                preview,
                session.Status.ToString(),
                session.IsUrgent,
                sentAtUtc,
                roomUnread,
                summary.TotalUnreadMessages,
                summary.WaitingRoomCount,
                eventType);

            results.Add((recipientId, evt));
        }

        return results;
    }

    public async Task<ExpertDashboardViewModel> GetExpertDashboardAsync(string userId, bool isAdmin, DateOnly? weekStart = null)
    {
        var profile = await _context.ExpertProfiles
            .Where(e => e.UserId == userId)
            .Select(e => new
            {
                e.User.FullName,
                e.Specialty,
                e.RatingAverage,
                e.TotalReviews
            })
            .AsNoTracking()
            .FirstOrDefaultAsync();

        var fullName = profile?.FullName
            ?? await _context.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync()
            ?? "Tư vấn viên";
        var specialty = profile?.Specialty ?? (isAdmin ? "Quản trị viên — Toàn hệ thống" : "Tư vấn chuyên môn 1-1");

        var query = _context.ConsultationSessions.AsQueryable();
        if (profile != null)
        {
            query = query.Where(s => s.ExpertProfile.UserId == userId);
        }
        else if (!isAdmin)
        {
            query = query.Where(s => s.ExpertProfile.UserId == userId);
        }

        var rows = await query
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.Subject,
                CategoryName = s.Category.Name,
                ClientName = s.User.FullName,
                s.ScheduledAt,
                s.UpdatedAt,
                s.Status,
                s.IsUrgent,
                UnreadCount = s.Status == ConsultationStatus.Cancelled
                    ? 0
                    : s.Messages.Count(m => !m.IsRead && m.SenderId != userId)
            })
            .AsNoTracking()
            .ToListAsync();

        var todayLocal = DateOnly.FromDateTime(DateTime.Now);
        var currentWeekMonday = GetMondayOfWeek(todayLocal);
        var targetMonday = weekStart.HasValue ? GetMondayOfWeek(weekStart.Value) : currentWeekMonday;
        var targetSunday = targetMonday.AddDays(6);

        var todayRemaining = 0;
        var todayTotal = 0;
        var todayUrgent = 0;
        var last7DaysConsulted = 0;
        var thisWeekScheduled = 0;
        var completedAll = 0;
        var inProgressAll = 0;
        var pendingAll = 0;

        var eventsByDay = new Dictionary<DateOnly, List<ExpertCalendarEventDto>>();
        for (var d = 0; d < 7; d++)
        {
            eventsByDay[targetMonday.AddDays(d)] = new List<ExpertCalendarEventDto>();
        }

        foreach (var r in rows)
        {
            var scheduledUtc = NormalizeUtc(r.ScheduledAt);
            var updatedUtc = NormalizeUtc(r.UpdatedAt);
            var scheduledLocal = scheduledUtc.ToLocalTime();
            var updatedLocal = updatedUtc.ToLocalTime();
            var scheduledDate = DateOnly.FromDateTime(scheduledLocal);
            var updatedDate = DateOnly.FromDateTime(updatedLocal);

            switch (r.Status)
            {
                case ConsultationStatus.Completed:
                    completedAll++;
                    break;
                case ConsultationStatus.InProgress:
                    inProgressAll++;
                    break;
                case ConsultationStatus.Pending:
                    pendingAll++;
                    break;
            }

            if (scheduledDate == todayLocal && r.Status != ConsultationStatus.Cancelled)
            {
                todayTotal++;
                if (r.Status is ConsultationStatus.Pending or ConsultationStatus.InProgress)
                {
                    todayRemaining++;
                    if (r.IsUrgent) todayUrgent++;
                }
            }

            if (r.Status is ConsultationStatus.Completed or ConsultationStatus.InProgress)
            {
                var windowStart = todayLocal.AddDays(-7);
                if ((scheduledDate >= windowStart && scheduledDate <= todayLocal)
                    || (updatedDate >= windowStart && updatedDate <= todayLocal))
                {
                    last7DaysConsulted++;
                }
            }

            if (scheduledDate >= targetMonday && scheduledDate <= targetSunday)
            {
                if (r.Status != ConsultationStatus.Cancelled)
                {
                    thisWeekScheduled++;
                }

                eventsByDay[scheduledDate].Add(new ExpertCalendarEventDto
                {
                    Id = r.Id,
                    Code = r.Code,
                    Subject = r.Subject,
                    CategoryName = r.CategoryName,
                    ClientName = r.ClientName,
                    ScheduledAtUtc = scheduledUtc,
                    LocalTimeLabel = scheduledLocal.ToString("HH:mm"),
                    LocalDateIso = scheduledDate.ToString("yyyy-MM-dd"),
                    Status = r.Status.ToString(),
                    IsUrgent = r.IsUrgent,
                    UnreadCount = r.UnreadCount
                });
            }
        }

        string[] dayNames = ["Thứ 2", "Thứ 3", "Thứ 4", "Thứ 5", "Thứ 6", "Thứ 7", "Chủ nhật"];
        var days = new List<ExpertCalendarDayDto>(7);
        for (var i = 0; i < 7; i++)
        {
            var date = targetMonday.AddDays(i);
            var dayEvents = eventsByDay[date]
                .OrderBy(e => e.ScheduledAtUtc)
                .ThenBy(e => e.Id)
                .ToList();

            days.Add(new ExpertCalendarDayDto
            {
                DateIso = date.ToString("yyyy-MM-dd"),
                DayName = dayNames[i],
                DayNumber = date.Day,
                MonthLabel = date.ToString("dd/MM"),
                IsToday = date == todayLocal,
                Events = dayEvents
            });
        }

        return new ExpertDashboardViewModel
        {
            ExpertFullName = fullName,
            Specialty = specialty,
            RatingAverage = profile?.RatingAverage ?? 0,
            TotalReviews = profile?.TotalReviews ?? 0,
            TodayRemainingCount = todayRemaining,
            TodayTotalCount = todayTotal,
            TodayUrgentCount = todayUrgent,
            Last7DaysConsultedCount = last7DaysConsulted,
            ThisWeekScheduledCount = thisWeekScheduled,
            TotalConsultedAllTime = completedAll + inProgressAll,
            CompletedAllTime = completedAll,
            InProgressAllTime = inProgressAll,
            PendingAllTime = pendingAll,
            WeekStartIso = targetMonday.ToString("yyyy-MM-dd"),
            WeekEndIso = targetSunday.ToString("yyyy-MM-dd"),
            WeekRangeLabel = $"{targetMonday:dd/MM/yyyy} – {targetSunday:dd/MM/yyyy}",
            PrevWeekStartIso = targetMonday.AddDays(-7).ToString("yyyy-MM-dd"),
            NextWeekStartIso = targetMonday.AddDays(7).ToString("yyyy-MM-dd"),
            CurrentWeekStartIso = currentWeekMonday.ToString("yyyy-MM-dd"),
            Days = days
        };
    }

    private static DateOnly GetMondayOfWeek(DateOnly date)
    {
        var diff = ((int)date.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        return date.AddDays(-diff);
    }

    private static DateTime NormalizeUtc(DateTime dt) => dt.Kind switch
    {
        DateTimeKind.Utc => dt,
        DateTimeKind.Local => dt.ToUniversalTime(),
        _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
    };

    private static string? TruncatePreview(string? text, int maxLength = 90)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var clean = text.Trim().Replace("\r", " ").Replace("\n", " ");
        return clean.Length <= maxLength ? clean : clean[..(maxLength - 1)] + "…";
    }

    private async Task<ChatMessageDto?> LoadMessageDtoAsync(int sessionId, string clientMessageId)
    {
        return await _context.ConsultationMessages
            .Where(m => m.SessionId == sessionId && m.ClientMessageId == clientMessageId)
            .Select(m => new ChatMessageDto(
                m.Id,
                m.SessionId,
                m.SenderId,
                m.Sender.FullName,
                m.Content,
                m.SentAt,
                m.IsRead,
                m.ReadAt,
                m.ClientMessageId))
            .AsNoTracking()
            .FirstOrDefaultAsync();
    }
}
