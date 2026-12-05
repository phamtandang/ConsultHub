using ConsultHub.Data;
using ConsultHub.Hubs;
using ConsultHub.Models.Entities;
using ConsultHub.Models.ViewModels;
using ConsultHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Controllers;

[Authorize]
public class ConsultationsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICacheService _cache;
    private readonly INotificationQueue _notificationQueue;
    private readonly IConsultationChatService _chatService;
    private readonly IHubContext<ConsultationHub> _hubContext;

    public ConsultationsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ICacheService cache,
        INotificationQueue notificationQueue,
        IConsultationChatService chatService,
        IHubContext<ConsultationHub> hubContext)
    {
        _context = context;
        _userManager = userManager;
        _cache = cache;
        _notificationQueue = notificationQueue;
        _chatService = chatService;
        _hubContext = hubContext;
    }

    public async Task<IActionResult> Index(ConsultationStatus? status, string? search, bool unreadOnly = false)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var isAdmin = User.IsInRole("Admin");
        var isExpert = User.IsInRole("Expert");

        var allAccessible = await _chatService.GetRoomListAsync(user.Id, isAdmin, isExpert);
        var filtered = await _chatService.GetRoomListAsync(user.Id, isAdmin, isExpert, status, search, unreadOnly);

        var vm = new ConsultationInboxViewModel
        {
            Rooms = filtered.ToList(),
            StatusFilter = status,
            Search = search,
            UnreadOnly = unreadOnly,
            TotalCount = allAccessible.Count,
            WaitingCount = allAccessible.Count(r => r.Status == ConsultationStatus.Pending),
            ActiveCount = allAccessible.Count(r => r.Status == ConsultationStatus.InProgress),
            UnreadRoomCount = allAccessible.Count(r => r.UnreadCount > 0),
            TotalUnreadMessages = allAccessible.Sum(r => r.UnreadCount)
        };

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> UnreadSummary()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var summary = await _chatService.GetUnreadSummaryAsync(user.Id, User.IsInRole("Admin"));
        return Json(summary);
    }

    [Authorize(Roles = "Expert,Admin")]
    [HttpGet]
    public async Task<IActionResult> Dashboard(string? weekStart = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        DateOnly? parsedWeek = DateOnly.TryParse(weekStart, out var ws) ? ws : null;
        var vm = await _chatService.GetExpertDashboardAsync(user.Id, User.IsInRole("Admin"), parsedWeek);
        return View(vm);
    }

    [Authorize(Roles = "Expert,Admin")]
    [HttpGet]
    public async Task<IActionResult> DashboardData(string? weekStart = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        DateOnly? parsedWeek = DateOnly.TryParse(weekStart, out var ws) ? ws : null;
        var vm = await _chatService.GetExpertDashboardAsync(user.Id, User.IsInRole("Admin"), parsedWeek);
        return Json(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? expertId)
    {
        var experts = await _context.ExpertProfiles
            .Where(e => e.IsApproved && e.IsAvailable)
            .Include(e => e.User)
            .Include(e => e.Category)
            .OrderByDescending(e => e.RatingAverage)
            .AsNoTracking()
            .ToListAsync();

        var vm = new ConsultationCreateViewModel
        {
            ExpertProfileId = expertId ?? (experts.FirstOrDefault()?.Id ?? 0),
            ScheduledAt = DateTime.Now.AddDays(1).Date.AddHours(9),
            Experts = experts
        };

        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Create(ConsultationCreateViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        model.Experts = await _context.ExpertProfiles
            .Where(e => e.IsApproved && e.IsAvailable)
            .Include(e => e.User)
            .Include(e => e.Category)
            .OrderByDescending(e => e.RatingAverage)
            .AsNoTracking()
            .ToListAsync();

        var expert = await _context.ExpertProfiles
            .Include(e => e.User)
            .FirstOrDefaultAsync(e => e.Id == model.ExpertProfileId && e.IsApproved);

        if (expert == null)
        {
            ModelState.AddModelError(nameof(model.ExpertProfileId), "Chuyên gia được chọn không hợp lệ.");
        }
        else if (expert.UserId == user.Id)
        {
            ModelState.AddModelError(nameof(model.ExpertProfileId), "Bạn không thể tự đặt lịch tư vấn với chính mình.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var count = await _context.ConsultationSessions.CountAsync() + 1;
        var code = $"TV-{DateTime.UtcNow:yyyy}-{count:D4}";
        while (await _context.ConsultationSessions.AnyAsync(s => s.Code == code))
        {
            count++;
            code = $"TV-{DateTime.UtcNow:yyyy}-{count:D4}";
        }

        var scheduledUtc = model.ScheduledAt.Kind switch
        {
            DateTimeKind.Utc => model.ScheduledAt,
            DateTimeKind.Local => model.ScheduledAt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(model.ScheduledAt, DateTimeKind.Local).ToUniversalTime()
        };

        var session = new ConsultationSession
        {
            Code = code,
            UserId = user.Id,
            ExpertProfileId = expert!.Id,
            CategoryId = expert.CategoryId,
            Subject = model.Subject.Trim(),
            Description = model.Description.Trim(),
            ScheduledAt = scheduledUtc,
            Status = ConsultationStatus.Pending,
            IsUrgent = model.IsUrgent,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _context.ConsultationSessions.Add(session);
        await _context.SaveChangesAsync();

        _context.ConsultationMessages.Add(new ConsultationMessage
        {
            SessionId = session.Id,
            SenderId = user.Id,
            Content = model.Description.Trim(),
            SentAt = DateTime.UtcNow,
            IsRead = false,
            ClientMessageId = Guid.NewGuid().ToString("N")
        });
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        await _notificationQueue.EnqueueAsync(new ConsultationBookedJob(
            session.Id,
            session.Code,
            session.Subject,
            user.Id,
            user.FullName,
            expert.UserId,
            expert.User.Email!,
            model.Description.Trim(),
            session.IsUrgent,
            session.ScheduledAt));

        TempData["Success"] = $"Đặt lịch tư vấn thành công! Mã phiên của bạn là {session.Code}.";
        return RedirectToAction(nameof(Details), new { id = session.Id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var session = await LoadSessionMetadataAsync(id);
        if (session == null) return NotFound();

        var isAdmin = User.IsInRole("Admin");
        if (!CanAccessSession(session, user.Id)) return Forbid();

        var readResult = await _chatService.MarkMessagesReadAsync(id, user.Id, isAdmin);
        if (readResult.UpdatedCount > 0)
        {
            await _hubContext.Clients.Group(ConsultationHub.GroupName(id)).SendAsync("MessagesRead", new
            {
                sessionId = id,
                readerUserId = user.Id,
                readResult.UpdatedCount,
                readResult.LastReadMessageId,
                readResult.ReadAtUtc
            });

            await _notificationQueue.EnqueueAsync(new UnreadSummarySyncJob(user.Id, isAdmin));
        }

        var history = await _chatService.GetHistoryPageAsync(id, user.Id, isAdmin, beforeId: null, take: 30);
        var sidebarRooms = await _chatService.GetRoomListAsync(user.Id, isAdmin, User.IsInRole("Expert"));
        var compactRooms = sidebarRooms
            .Where(r => r.Id == id || r.UnreadCount > 0 || r.Status == ConsultationStatus.Pending || r.Status == ConsultationStatus.InProgress)
            .Take(12)
            .ToList();

        var isAssignedExpert = session.ExpertProfile.UserId == user.Id;
        var isOwner = session.UserId == user.Id;

        var vm = new ConsultationDetailsViewModel
        {
            Session = session,
            Messages = history.Messages,
            SidebarRooms = compactRooms,
            HasMoreMessages = history.HasMore,
            NextBeforeId = history.NextBeforeId,
            CurrentUserId = user.Id,
            CurrentUserFullName = user.FullName,
            CanManageStatus = isAdmin || isAssignedExpert,
            CanCancel = isOwner && session.Status == ConsultationStatus.Pending,
            CanReview = isOwner && session.Status == ConsultationStatus.Completed && session.Review == null
        };

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> History(int id, int? beforeId, int take = 30)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var isAdmin = User.IsInRole("Admin");
        var sessionExists = await _context.ConsultationSessions.AnyAsync(s => s.Id == id);
        if (!sessionExists) return NotFound();

        if (!await _chatService.CanAccessSessionAsync(id, user.Id, isAdmin))
        {
            return Forbid();
        }

        var page = await _chatService.GetHistoryPageAsync(id, user.Id, isAdmin, beforeId, take);
        return Json(page);
    }

    [HttpGet]
    public async Task<IActionResult> Messages(int id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var sessionExists = await _context.ConsultationSessions.AnyAsync(s => s.Id == id);
        if (!sessionExists) return NotFound();

        var isAdmin = User.IsInRole("Admin");
        if (!await _chatService.CanAccessSessionAsync(id, user.Id, isAdmin))
        {
            return Forbid();
        }

        var page = await _chatService.GetHistoryPageAsync(id, user.Id, isAdmin, beforeId: null, take: 30);
        return PartialView("_MessageListPartial", page.Messages);
    }

    [HttpPost]
    public async Task<IActionResult> SendMessage(int sessionId, string content, string? clientMessageId = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var isAdmin = User.IsInRole("Admin");
        ChatSaveResult result;
        try
        {
            result = await _chatService.SaveMessageAsync(sessionId, user.Id, isAdmin, content, clientMessageId);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return BadRequest(ex.Message);
        }

        var group = ConsultationHub.GroupName(sessionId);
        if (!result.IsDuplicate)
        {
            await _hubContext.Clients.Group(group).SendAsync("ReceiveMessage", result);
            if (result.StatusChangedTo != null)
            {
                await _hubContext.Clients.Group(group).SendAsync("SessionStatusChanged", new
                {
                    sessionId,
                    status = result.StatusChangedTo.Value.ToString()
                });
            }

            await _notificationQueue.EnqueueAsync(new ConsultationMessageSentJob(
                sessionId,
                user.Id,
                result.Message.SenderName,
                result.Message.Content,
                result.Message.SentAtUtc));
        }

        var page = await _chatService.GetHistoryPageAsync(sessionId, user.Id, isAdmin, beforeId: null, take: 30);
        return PartialView("_MessageListPartial", page.Messages);
    }

    [HttpPost]
    public async Task<IActionResult> UpdateStatus(int id, ConsultationStatus newStatus)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var session = await LoadSessionMetadataAsync(id);
        if (session == null) return NotFound();

        var isAdmin = User.IsInRole("Admin");
        var isAssignedExpert = session.ExpertProfile.UserId == user.Id;
        var isOwner = session.UserId == user.Id;

        if (!(isAdmin || isAssignedExpert || (isOwner && newStatus == ConsultationStatus.Cancelled && session.Status == ConsultationStatus.Pending)))
        {
            return Forbid();
        }

        session.Status = newStatus;
        session.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        await _hubContext.Clients.Group(ConsultationHub.GroupName(id)).SendAsync("SessionStatusChanged", new
        {
            sessionId = id,
            status = newStatus.ToString()
        });

        await _notificationQueue.EnqueueAsync(new ConsultationStatusChangedJob(
            session.Id,
            session.Code,
            session.Subject,
            session.User.Email!,
            session.UserId,
            newStatus.ToString()));

        TempData["Success"] = $"Đã cập nhật trạng thái phiên tư vấn {session.Code}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> SubmitReview(int sessionId, int rating, string? comment)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var session = await LoadSessionMetadataAsync(sessionId);
        if (session == null) return NotFound();

        if (session.UserId != user.Id) return Forbid();
        if (session.Status != ConsultationStatus.Completed)
        {
            TempData["Error"] = "Chỉ có thể đánh giá sau khi phiên tư vấn đã hoàn thành.";
            return RedirectToAction(nameof(Details), new { id = sessionId });
        }

        if (session.Review != null)
        {
            TempData["Error"] = "Bạn đã đánh giá phiên tư vấn này rồi.";
            return RedirectToAction(nameof(Details), new { id = sessionId });
        }

        rating = Math.Clamp(rating, 1, 5);
        var review = new ExpertReview
        {
            SessionId = session.Id,
            UserId = user.Id,
            ExpertProfileId = session.ExpertProfileId,
            Rating = rating,
            Comment = comment?.Trim(),
            CreatedAt = DateTime.UtcNow
        };
        _context.ExpertReviews.Add(review);
        await _context.SaveChangesAsync();

        var expert = await _context.ExpertProfiles.FindAsync(session.ExpertProfileId);
        if (expert != null)
        {
            var stats = await _context.ExpertReviews
                .Where(r => r.ExpertProfileId == expert.Id && !r.IsHidden)
                .ToListAsync();
            expert.TotalReviews = stats.Count;
            expert.RatingAverage = stats.Count > 0 ? Math.Round(stats.Average(r => r.Rating), 2) : 0;
            await _context.SaveChangesAsync();
        }

        await _cache.InvalidateDomainCachesAsync();
        TempData["Success"] = "Cảm ơn bạn đã gửi đánh giá cho chuyên gia!";
        return RedirectToAction(nameof(Details), new { id = sessionId });
    }

    private async Task<ConsultationSession?> LoadSessionMetadataAsync(int id)
    {
        return await _context.ConsultationSessions
            .Include(s => s.User)
            .Include(s => s.Category)
            .Include(s => s.ExpertProfile)
                .ThenInclude(e => e.User)
            .Include(s => s.Review)
            .FirstOrDefaultAsync(s => s.Id == id);
    }

    private bool CanAccessSession(ConsultationSession session, string currentUserId)
    {
        return User.IsInRole("Admin")
            || session.UserId == currentUserId
            || session.ExpertProfile.UserId == currentUserId;
    }
}
