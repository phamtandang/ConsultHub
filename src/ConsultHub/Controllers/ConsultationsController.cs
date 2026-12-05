using ConsultHub.Data;
using ConsultHub.Models.Entities;
using ConsultHub.Models.ViewModels;
using ConsultHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Controllers;

[Authorize]
public class ConsultationsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICacheService _cache;
    private readonly INotificationService _notifications;

    public ConsultationsController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ICacheService cache,
        INotificationService notifications)
    {
        _context = context;
        _userManager = userManager;
        _cache = cache;
        _notifications = notifications;
    }

    public async Task<IActionResult> Index(ConsultationStatus? status, string? search)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var isAdmin = User.IsInRole("Admin");
        var isExpert = User.IsInRole("Expert");

        var query = _context.ConsultationSessions
            .Include(s => s.User)
            .Include(s => s.Category)
            .Include(s => s.ExpertProfile)
                .ThenInclude(e => e.User)
            .Include(s => s.Messages)
            .Include(s => s.Review)
            .AsQueryable();

        if (!isAdmin)
        {
            if (isExpert)
            {
                query = query.Where(s => s.UserId == user.Id || s.ExpertProfile.UserId == user.Id);
            }
            else
            {
                query = query.Where(s => s.UserId == user.Id);
            }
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

        ViewBag.StatusFilter = status;
        ViewBag.Search = search;

        var sessions = await query
            .OrderByDescending(s => s.UpdatedAt)
            .AsNoTracking()
            .ToListAsync();

        return View(sessions);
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

        var session = new ConsultationSession
        {
            Code = code,
            UserId = user.Id,
            ExpertProfileId = expert!.Id,
            CategoryId = expert.CategoryId,
            Subject = model.Subject.Trim(),
            Description = model.Description.Trim(),
            ScheduledAt = model.ScheduledAt,
            Status = ConsultationStatus.Pending,
            IsUrgent = model.IsUrgent,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _context.ConsultationSessions.Add(session);
        await _context.SaveChangesAsync();

        // Add initial message from the user's description
        _context.ConsultationMessages.Add(new ConsultationMessage
        {
            SessionId = session.Id,
            SenderId = user.Id,
            Content = model.Description.Trim(),
            SentAt = DateTime.UtcNow,
            IsRead = false
        });
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        await _notifications.SendEmailNotificationAsync(
            expert.User.Email!,
            $"[ConsultHub] Yêu cầu tư vấn mới ({session.Code})",
            $"Người dùng {user.FullName} đã đặt lịch tư vấn chủ đề '{session.Subject}'.");

        TempData["Success"] = $"Đặt lịch tư vấn thành công! Mã phiên của bạn là {session.Code}.";
        return RedirectToAction(nameof(Details), new { id = session.Id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var session = await LoadSessionAuthorizedAsync(id, user.Id);
        if (session == null) return NotFound();
        if (!CanAccessSession(session, user.Id)) return Forbid();

        var isAdmin = User.IsInRole("Admin");
        var isAssignedExpert = session.ExpertProfile.UserId == user.Id;
        var isOwner = session.UserId == user.Id;

        var vm = new ConsultationDetailsViewModel
        {
            Session = session,
            Messages = session.Messages.OrderBy(m => m.SentAt).ToList(),
            CanManageStatus = isAdmin || isAssignedExpert,
            CanCancel = isOwner && session.Status == ConsultationStatus.Pending,
            CanReview = isOwner && session.Status == ConsultationStatus.Completed && session.Review == null
        };

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Messages(int id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var session = await LoadSessionAuthorizedAsync(id, user.Id);
        if (session == null) return NotFound();
        if (!CanAccessSession(session, user.Id)) return Forbid();

        return PartialView("_MessageListPartial", session.Messages.OrderBy(m => m.SentAt).ToList());
    }

    [HttpPost]
    public async Task<IActionResult> SendMessage(int sessionId, string content)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var session = await LoadSessionAuthorizedAsync(sessionId, user.Id);
        if (session == null) return NotFound();
        if (!CanAccessSession(session, user.Id)) return Forbid();

        if (session.Status == ConsultationStatus.Cancelled)
        {
            return BadRequest("Phiên tư vấn đã bị hủy, không thể gửi tin nhắn.");
        }

        if (string.IsNullOrWhiteSpace(content) || content.Trim().Length > 2000)
        {
            return BadRequest("Nội dung tin nhắn không hợp lệ (1–2000 ký tự).");
        }

        var message = new ConsultationMessage
        {
            SessionId = session.Id,
            SenderId = user.Id,
            Content = content.Trim(),
            SentAt = DateTime.UtcNow,
            IsRead = false
        };

        _context.ConsultationMessages.Add(message);

        if (session.Status == ConsultationStatus.Pending && session.ExpertProfile.UserId == user.Id)
        {
            session.Status = ConsultationStatus.InProgress;
        }
        session.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        var updatedMessages = await _context.ConsultationMessages
            .Where(m => m.SessionId == session.Id)
            .Include(m => m.Sender)
            .OrderBy(m => m.SentAt)
            .AsNoTracking()
            .ToListAsync();

        return PartialView("_MessageListPartial", updatedMessages);
    }

    [HttpPost]
    public async Task<IActionResult> UpdateStatus(int id, ConsultationStatus newStatus)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var session = await LoadSessionAuthorizedAsync(id, user.Id);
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

        await _notifications.SendEmailNotificationAsync(
            session.User.Email!,
            $"[ConsultHub] Cập nhật trạng thái phiên {session.Code}",
            $"Phiên tư vấn '{session.Subject}' đã được cập nhật sang trạng thái: {newStatus}.");

        TempData["Success"] = $"Đã cập nhật trạng thái phiên tư vấn {session.Code}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> SubmitReview(int sessionId, int rating, string? comment)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        var session = await LoadSessionAuthorizedAsync(sessionId, user.Id);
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

        // Recalculate expert rating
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

    private async Task<ConsultationSession?> LoadSessionAuthorizedAsync(int id, string userId)
    {
        return await _context.ConsultationSessions
            .Include(s => s.User)
            .Include(s => s.Category)
            .Include(s => s.ExpertProfile)
                .ThenInclude(e => e.User)
            .Include(s => s.Messages)
                .ThenInclude(m => m.Sender)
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
