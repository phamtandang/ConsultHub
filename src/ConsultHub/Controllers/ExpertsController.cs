using ConsultHub.Data;
using ConsultHub.Models.Entities;
using ConsultHub.Models.ViewModels;
using ConsultHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Controllers;

public class ExpertsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICacheService _cache;
    private readonly INotificationService _notifications;

    private const int PageSize = 6;

    public ExpertsController(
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

    [AllowAnonymous]
    public async Task<IActionResult> Index(string? search, int? categoryId, int? minYears, string sortBy = "rating", int page = 1)
    {
        var vm = await BuildExpertListViewModelAsync(search, categoryId, minYears, sortBy, page);
        return View(vm);
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Filter(string? search, int? categoryId, int? minYears, string sortBy = "rating", int page = 1)
    {
        var vm = await BuildExpertListViewModelAsync(search, categoryId, minYears, sortBy, page);
        return PartialView("_ExpertListPartial", vm);
    }

    private async Task<ExpertListViewModel> BuildExpertListViewModelAsync(
        string? search,
        int? categoryId,
        int? minYears,
        string sortBy,
        int page)
    {
        var isAdmin = User.IsInRole("Admin");

        var categories = await _cache.GetOrCreateMemoryAsync(
            CacheKeys.ActiveCategories,
            () => _context.Categories.Where(c => c.IsActive).OrderBy(c => c.DisplayOrder).AsNoTracking().ToListAsync());

        var query = _context.ExpertProfiles
            .Include(e => e.User)
            .Include(e => e.Category)
            .AsQueryable();

        if (!isAdmin)
        {
            query = query.Where(e => e.IsApproved);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(e =>
                e.User.FullName.ToLower().Contains(term) ||
                e.Title.ToLower().Contains(term) ||
                e.Specialty.ToLower().Contains(term) ||
                e.Organization.ToLower().Contains(term));
        }

        if (categoryId.HasValue && categoryId.Value > 0)
        {
            query = query.Where(e => e.CategoryId == categoryId.Value);
        }

        if (minYears.HasValue && minYears.Value > 0)
        {
            query = query.Where(e => e.YearsOfExperience >= minYears.Value);
        }

        query = sortBy switch
        {
            "experience" => query.OrderByDescending(e => e.YearsOfExperience).ThenByDescending(e => e.RatingAverage),
            "fee_asc" => query.OrderBy(e => e.ConsultationFee).ThenByDescending(e => e.RatingAverage),
            "newest" => query.OrderByDescending(e => e.CreatedAt),
            _ => query.OrderByDescending(e => e.IsApproved).ThenByDescending(e => e.RatingAverage).ThenByDescending(e => e.TotalReviews)
        };

        var totalCount = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var items = await query
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .AsNoTracking()
            .ToListAsync();

        return new ExpertListViewModel
        {
            Experts = items,
            Categories = categories,
            Search = search,
            CategoryId = categoryId,
            MinYears = minYears,
            SortBy = sortBy,
            CurrentPage = page,
            TotalPages = totalPages,
            TotalCount = totalCount,
            IncludePendingForAdmin = isAdmin
        };
    }

    [AllowAnonymous]
    public async Task<IActionResult> Details(int id)
    {
        var expert = await _context.ExpertProfiles
            .Include(e => e.User)
            .Include(e => e.Category)
            .Include(e => e.Reviews.Where(r => !r.IsHidden))
                .ThenInclude(r => r.User)
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id);

        if (expert == null || (!expert.IsApproved && !User.IsInRole("Admin")))
        {
            return NotFound();
        }

        // Save recently viewed experts in Session
        var existing = HttpContext.Session.GetString("RecentExpertIds") ?? string.Empty;
        var ids = existing.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        var idStr = id.ToString();
        ids.Remove(idStr);
        ids.Insert(0, idStr);
        HttpContext.Session.SetString("RecentExpertIds", string.Join(",", ids.Take(5)));

        return View(expert);
    }

    [Authorize(Roles = "User")]
    [HttpGet]
    public async Task<IActionResult> Apply()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        if (await _context.ExpertProfiles.AnyAsync(e => e.UserId == user.Id))
        {
            TempData["Success"] = "Hồ sơ đăng ký chuyên gia của bạn đã được ghi nhận và đang chờ duyệt.";
            return RedirectToAction(nameof(Index));
        }

        var categories = await _context.Categories.Where(c => c.IsActive).OrderBy(c => c.DisplayOrder).ToListAsync();
        return View(new ExpertFormViewModel
        {
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            Categories = categories,
            IsApproved = false,
            IsAvailable = true
        });
    }

    [Authorize(Roles = "User")]
    [HttpPost]
    public async Task<IActionResult> Apply(ExpertFormViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        model.Categories = await _context.Categories.Where(c => c.IsActive).OrderBy(c => c.DisplayOrder).ToListAsync();
        model.Email = user.Email ?? model.Email;
        model.FullName = user.FullName;

        if (await _context.ExpertProfiles.AnyAsync(e => e.UserId == user.Id))
        {
            TempData["Error"] = "Bạn đã có hồ sơ chuyên gia trên hệ thống.";
            return RedirectToAction(nameof(Index));
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var profile = new ExpertProfile
        {
            UserId = user.Id,
            CategoryId = model.CategoryId,
            Title = model.Title.Trim(),
            Organization = model.Organization.Trim(),
            YearsOfExperience = model.YearsOfExperience,
            Specialty = model.Specialty.Trim(),
            Bio = model.Bio?.Trim(),
            ConsultationFee = model.ConsultationFee,
            IsApproved = false,
            IsAvailable = true,
            CreatedAt = DateTime.UtcNow
        };

        _context.ExpertProfiles.Add(profile);
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = "Đã gửi hồ sơ đăng ký trở thành Chuyên gia! Quản trị viên sẽ xem xét và phê duyệt sớm nhất.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var categories = await _context.Categories.Where(c => c.IsActive).OrderBy(c => c.DisplayOrder).ToListAsync();
        return View(new ExpertFormViewModel
        {
            Categories = categories,
            IsApproved = true,
            IsAvailable = true
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create(ExpertFormViewModel model)
    {
        model.Categories = await _context.Categories.Where(c => c.IsActive).OrderBy(c => c.DisplayOrder).ToListAsync();

        if (string.IsNullOrWhiteSpace(model.Password) || model.Password.Length < 6)
        {
            ModelState.AddModelError(nameof(model.Password), "Vui lòng nhập mật khẩu tối thiểu 6 ký tự cho tài khoản chuyên gia mới.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var existingUser = await _userManager.FindByEmailAsync(model.Email.Trim());
        if (existingUser != null)
        {
            ModelState.AddModelError(nameof(model.Email), "Email này đã tồn tại trên hệ thống.");
            return View(model);
        }

        var user = new ApplicationUser
        {
            UserName = model.Email.Trim(),
            Email = model.Email.Trim(),
            FullName = model.FullName.Trim(),
            Bio = model.Bio?.Trim(),
            EmailConfirmed = true,
            IsActive = true
        };

        var createResult = await _userManager.CreateAsync(user, model.Password!);
        if (!createResult.Succeeded)
        {
            foreach (var err in createResult.Errors)
            {
                ModelState.AddModelError(string.Empty, err.Description);
            }
            return View(model);
        }

        await _userManager.AddToRoleAsync(user, "Expert");

        var profile = new ExpertProfile
        {
            UserId = user.Id,
            CategoryId = model.CategoryId,
            Title = model.Title.Trim(),
            Organization = model.Organization.Trim(),
            YearsOfExperience = model.YearsOfExperience,
            Specialty = model.Specialty.Trim(),
            Bio = model.Bio?.Trim(),
            ConsultationFee = model.ConsultationFee,
            IsApproved = model.IsApproved,
            IsAvailable = model.IsAvailable,
            CreatedAt = DateTime.UtcNow
        };

        _context.ExpertProfiles.Add(profile);
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = $"Đã thêm chuyên gia '{user.FullName}' thành công.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var expert = await _context.ExpertProfiles
            .Include(e => e.User)
            .FirstOrDefaultAsync(e => e.Id == id);
        if (expert == null) return NotFound();

        var categories = await _context.Categories.OrderBy(c => c.DisplayOrder).ToListAsync();
        return View(new ExpertFormViewModel
        {
            Id = expert.Id,
            UserId = expert.UserId,
            FullName = expert.User.FullName,
            Email = expert.User.Email ?? string.Empty,
            CategoryId = expert.CategoryId,
            Title = expert.Title,
            Organization = expert.Organization,
            YearsOfExperience = expert.YearsOfExperience,
            Specialty = expert.Specialty,
            Bio = expert.Bio,
            ConsultationFee = expert.ConsultationFee,
            IsApproved = expert.IsApproved,
            IsAvailable = expert.IsAvailable,
            Categories = categories
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Edit(int id, ExpertFormViewModel model)
    {
        if (id != model.Id) return BadRequest();

        model.Categories = await _context.Categories.OrderBy(c => c.DisplayOrder).ToListAsync();
        var expert = await _context.ExpertProfiles.Include(e => e.User).FirstOrDefaultAsync(e => e.Id == id);
        if (expert == null) return NotFound();

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        expert.User.FullName = model.FullName.Trim();
        expert.CategoryId = model.CategoryId;
        expert.Title = model.Title.Trim();
        expert.Organization = model.Organization.Trim();
        expert.YearsOfExperience = model.YearsOfExperience;
        expert.Specialty = model.Specialty.Trim();
        expert.Bio = model.Bio?.Trim();
        expert.ConsultationFee = model.ConsultationFee;
        expert.IsApproved = model.IsApproved;
        expert.IsAvailable = model.IsAvailable;

        if (expert.IsApproved && !await _userManager.IsInRoleAsync(expert.User, "Expert"))
        {
            await _userManager.AddToRoleAsync(expert.User, "Expert");
        }

        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = $"Đã cập nhật thông tin chuyên gia '{expert.User.FullName}'.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> ToggleApproval(int id)
    {
        var expert = await _context.ExpertProfiles
            .Include(e => e.User)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (expert == null) return NotFound();

        expert.IsApproved = !expert.IsApproved;
        if (expert.IsApproved)
        {
            expert.IsAvailable = true;
            if (!await _userManager.IsInRoleAsync(expert.User, "Expert"))
            {
                await _userManager.AddToRoleAsync(expert.User, "Expert");
            }
            await _notifications.SendEmailNotificationAsync(
                expert.User.Email!,
                "Hồ sơ Chuyên gia ConsultHub đã được phê duyệt",
                $"Chúc mừng {expert.User.FullName}, hồ sơ chuyên gia của bạn đã được phê duyệt và hiển thị trên hệ thống.");
        }

        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = expert.IsApproved
            ? $"Đã phê duyệt chuyên gia '{expert.User.FullName}'."
            : $"Đã tạm ẩn hồ sơ chuyên gia '{expert.User.FullName}'.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var expert = await _context.ExpertProfiles
            .Include(e => e.User)
            .Include(e => e.ConsultationSessions)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (expert == null) return NotFound();

        if (expert.ConsultationSessions.Any())
        {
            expert.IsApproved = false;
            expert.IsAvailable = false;
            await _context.SaveChangesAsync();
            await _cache.InvalidateDomainCachesAsync();
            TempData["Success"] = $"Chuyên gia '{expert.User.FullName}' đã có lịch sử tư vấn nên được chuyển sang trạng thái Ngưng hoạt động.";
            return RedirectToAction(nameof(Index));
        }

        _context.ExpertProfiles.Remove(expert);
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = $"Đã xóa hồ sơ chuyên gia '{expert.User.FullName}'.";
        return RedirectToAction(nameof(Index));
    }
}
