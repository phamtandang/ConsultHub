using System.Text;
using ConsultHub.Data;
using ConsultHub.Models.Entities;
using ConsultHub.Models.ViewModels;
using ConsultHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Controllers;

[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICacheService _cache;
    private readonly IStatisticsService _stats;
    private readonly INotificationService _notifications;
    private readonly INotificationQueue _notificationQueue;
    private readonly InfrastructureStatus _infra;

    public AdminController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ICacheService cache,
        IStatisticsService stats,
        INotificationService notifications,
        INotificationQueue notificationQueue,
        InfrastructureStatus infra)
    {
        _context = context;
        _userManager = userManager;
        _cache = cache;
        _stats = stats;
        _notifications = notifications;
        _notificationQueue = notificationQueue;
        _infra = infra;
    }

    public async Task<IActionResult> Dashboard()
    {
        var cachedResult = await _cache.GetOrCreateWithMetricsAsync(
            CacheKeys.DashboardStats,
            () => _stats.GetDashboardStatsAsync(),
            absoluteExpiration: TimeSpan.FromMinutes(10),
            slidingExpiration: TimeSpan.FromMinutes(3));

        var vm = new AdminDashboardViewModel
        {
            Stats = cachedResult.Data,
            IsCacheHit = cachedResult.IsCacheHit,
            ElapsedMs = cachedResult.ElapsedMs,
            CacheLayer = cachedResult.CacheLayer,
            RecentNotifications = _notifications.GetRecentNotifications(8),
            QueueMetrics = _notificationQueue.GetMetrics(),
            Infrastructure = _infra
        };

        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> ClearCache()
    {
        await _cache.InvalidateDomainCachesAsync();
        TempData["Success"] = "Đã xóa toàn bộ bộ nhớ đệm (IMemoryCache & IDistributedCache). Lần tải tiếp theo sẽ truy vấn lại từ SQLite.";
        return RedirectToAction(nameof(Dashboard));
    }

    public async Task<IActionResult> Moderation()
    {
        var vm = new AdminModerationViewModel
        {
            Questions = await _context.CommunityQuestions
                .Include(q => q.Author)
                .Include(q => q.Category)
                .OrderBy(q => q.Status == QuestionStatus.Pending ? 0 : 1)
                .ThenByDescending(q => q.CreatedAt)
                .AsNoTracking()
                .ToListAsync(),
            Answers = await _context.CommunityAnswers
                .Include(a => a.Author)
                .Include(a => a.Question)
                .OrderByDescending(a => a.CreatedAt)
                .Take(30)
                .AsNoTracking()
                .ToListAsync(),
            Reviews = await _context.ExpertReviews
                .Include(r => r.User)
                .Include(r => r.ExpertProfile)
                    .ThenInclude(e => e.User)
                .OrderByDescending(r => r.CreatedAt)
                .AsNoTracking()
                .ToListAsync()
        };
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> ModerateQuestion(int id, string operation)
    {
        var question = await _context.CommunityQuestions.FindAsync(id);
        if (question == null) return NotFound();

        switch (operation)
        {
            case "approve":
                question.Status = QuestionStatus.Approved;
                break;
            case "hide":
                question.Status = question.Status == QuestionStatus.Hidden ? QuestionStatus.Approved : QuestionStatus.Hidden;
                break;
            case "pin":
                question.IsPinned = !question.IsPinned;
                break;
            case "delete":
                _context.CommunityQuestions.Remove(question);
                await _context.SaveChangesAsync();
                await _cache.InvalidateDomainCachesAsync();
                return Json(new { success = true, deleted = true });
            default:
                return BadRequest("Thao tác không hợp lệ.");
        }

        question.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        return Json(new
        {
            success = true,
            status = question.Status.ToString(),
            isPinned = question.IsPinned
        });
    }

    [HttpPost]
    public async Task<IActionResult> ModerateAnswer(int id)
    {
        var answer = await _context.CommunityAnswers.FindAsync(id);
        if (answer == null) return NotFound();

        answer.IsHidden = !answer.IsHidden;
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        return Json(new { success = true, isHidden = answer.IsHidden });
    }

    [HttpPost]
    public async Task<IActionResult> ModerateReview(int id)
    {
        var review = await _context.ExpertReviews.FindAsync(id);
        if (review == null) return NotFound();

        review.IsHidden = !review.IsHidden;
        await _context.SaveChangesAsync();

        var expert = await _context.ExpertProfiles.FindAsync(review.ExpertProfileId);
        if (expert != null)
        {
            var visibleReviews = await _context.ExpertReviews
                .Where(r => r.ExpertProfileId == expert.Id && !r.IsHidden)
                .ToListAsync();
            expert.TotalReviews = visibleReviews.Count;
            expert.RatingAverage = visibleReviews.Count > 0 ? Math.Round(visibleReviews.Average(r => r.Rating), 2) : 0;
            await _context.SaveChangesAsync();
        }

        await _cache.InvalidateDomainCachesAsync();
        return Json(new { success = true, isHidden = review.IsHidden });
    }

    public async Task<IActionResult> Users()
    {
        var users = await _userManager.Users
            .OrderByDescending(u => u.CreatedAt)
            .ToListAsync();

        var list = new List<AdminUserItemViewModel>();
        foreach (var u in users)
        {
            var roles = await _userManager.GetRolesAsync(u);
            list.Add(new AdminUserItemViewModel
            {
                Id = u.Id,
                FullName = u.FullName,
                Email = u.Email ?? string.Empty,
                Role = roles.FirstOrDefault() ?? "User",
                IsLockedOut = await _userManager.IsLockedOutAsync(u),
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt
            });
        }

        return View(list);
    }

    [HttpPost]
    public async Task<IActionResult> ChangeRole(string userId, string role)
    {
        if (role is not ("Admin" or "Expert" or "User"))
        {
            TempData["Error"] = "Vai trò không hợp lệ.";
            return RedirectToAction(nameof(Users));
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user == null) return NotFound();

        var currentAdminId = _userManager.GetUserId(User);
        if (user.Id == currentAdminId && role != "Admin")
        {
            TempData["Error"] = "Bạn không thể tự hạ quyền Admin của chính mình.";
            return RedirectToAction(nameof(Users));
        }

        var currentRoles = await _userManager.GetRolesAsync(user);
        await _userManager.RemoveFromRolesAsync(user, currentRoles);
        await _userManager.AddToRoleAsync(user, role);

        TempData["Success"] = $"Đã chuyển vai trò của '{user.FullName}' thành {role}.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    public async Task<IActionResult> ToggleLock(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null) return NotFound();

        if (user.Id == _userManager.GetUserId(User))
        {
            TempData["Error"] = "Không thể tự khóa tài khoản đang đăng nhập.";
            return RedirectToAction(nameof(Users));
        }

        user.IsActive = !user.IsActive;
        await _userManager.UpdateAsync(user);

        TempData["Success"] = user.IsActive
            ? $"Đã mở khóa tài khoản '{user.FullName}'."
            : $"Đã vô hiệu hóa tài khoản '{user.FullName}'.";
        return RedirectToAction(nameof(Users));
    }

    [HttpGet]
    public async Task<IActionResult> ExportReportCsv()
    {
        var stats = await _stats.GetDashboardStatsAsync();
        var sb = new StringBuilder();
        sb.AppendLine("Danh muc,So chuyen gia,So phien tu van,So cau hoi cong dong");
        foreach (var item in stats.CategoryStats)
        {
            var safeName = $"\"{item.CategoryName.Replace("\"", "\"\"")}\"";
            sb.AppendLine($"{safeName},{item.ExpertCount},{item.SessionCount},{item.QuestionCount}");
        }
        sb.AppendLine();
        sb.AppendLine("Chi so tong hop,Gia tri");
        sb.AppendLine($"Tong nguoi dung,{stats.TotalUsers}");
        sb.AppendLine($"Chuyen gia da duyet,{stats.TotalExperts}");
        sb.AppendLine($"Tong phien tu van,{stats.TotalSessions}");
        sb.AppendLine($"Phien hoan thanh,{stats.CompletedSessions}");
        sb.AppendLine($"Tong cau hoi cong dong,{stats.TotalQuestions}");
        sb.AppendLine($"Diem danh gia trung binh,{stats.AverageExpertRating}");

        var bom = Encoding.UTF8.GetPreamble();
        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var payload = bom.Concat(bytes).ToArray();

        return File(payload, "text/csv; charset=utf-8", $"ConsultHub_BaoCao_{DateTime.Now:yyyyMMdd}.csv");
    }

    [HttpGet]
    public async Task<IActionResult> ReportPrint()
    {
        var stats = await _stats.GetDashboardStatsAsync();
        return View(stats);
    }
}
