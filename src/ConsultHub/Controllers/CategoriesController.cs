using ConsultHub.Data;
using ConsultHub.Models.Entities;
using ConsultHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Controllers;

public class CategoriesController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICacheService _cache;

    public CategoriesController(ApplicationDbContext context, ICacheService cache)
    {
        _context = context;
        _cache = cache;
    }

    [AllowAnonymous]
    public async Task<IActionResult> Index(string? search)
    {
        var isAdmin = User.IsInRole("Admin");

        var query = _context.Categories
            .Include(c => c.Experts.Where(e => e.IsApproved))
            .Include(c => c.CommunityQuestions.Where(q => q.Status != QuestionStatus.Hidden))
            .Include(c => c.ConsultationSessions)
            .AsQueryable();

        if (!isAdmin)
        {
            query = query.Where(c => c.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(c =>
                c.Name.ToLower().Contains(term) ||
                (c.Description != null && c.Description.ToLower().Contains(term)));
        }

        ViewBag.Search = search;
        var list = await query.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name).AsNoTracking().ToListAsync();
        return View(list);
    }

    [AllowAnonymous]
    public async Task<IActionResult> Details(int id)
    {
        var category = await _context.Categories
            .Include(c => c.Experts.Where(e => e.IsApproved))
                .ThenInclude(e => e.User)
            .Include(c => c.CommunityQuestions.Where(q => q.Status == QuestionStatus.Approved || q.Status == QuestionStatus.Resolved))
                .ThenInclude(q => q.Author)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);

        if (category == null || (!category.IsActive && !User.IsInRole("Admin")))
        {
            return NotFound();
        }

        return View(category);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public IActionResult Create()
    {
        return View(new Category { IsActive = true, DisplayOrder = 6, IconClass = "bi-lightbulb" });
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Create(Category model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        model.Slug = model.Slug.Trim().ToLowerInvariant();
        if (await _context.Categories.AnyAsync(c => c.Slug == model.Slug))
        {
            ModelState.AddModelError(nameof(model.Slug), "Slug này đã tồn tại. Vui lòng chọn slug khác.");
            return View(model);
        }

        model.CreatedAt = DateTime.UtcNow;
        _context.Categories.Add(model);
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = $"Đã tạo danh mục '{model.Name}' thành công.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var category = await _context.Categories.FindAsync(id);
        if (category == null)
        {
            return NotFound();
        }
        return View(category);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Edit(int id, Category model)
    {
        if (id != model.Id)
        {
            return BadRequest();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var existing = await _context.Categories.FindAsync(id);
        if (existing == null)
        {
            return NotFound();
        }

        var normalizedSlug = model.Slug.Trim().ToLowerInvariant();
        if (await _context.Categories.AnyAsync(c => c.Slug == normalizedSlug && c.Id != id))
        {
            ModelState.AddModelError(nameof(model.Slug), "Slug này đã được sử dụng bởi danh mục khác.");
            return View(model);
        }

        existing.Name = model.Name.Trim();
        existing.Slug = normalizedSlug;
        existing.Description = model.Description?.Trim();
        existing.IconClass = string.IsNullOrWhiteSpace(model.IconClass) ? "bi-chat-dots" : model.IconClass.Trim();
        existing.DisplayOrder = model.DisplayOrder;
        existing.IsActive = model.IsActive;

        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = $"Đã cập nhật danh mục '{existing.Name}'.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var category = await _context.Categories
            .Include(c => c.Experts)
            .Include(c => c.ConsultationSessions)
            .Include(c => c.CommunityQuestions)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (category == null)
        {
            return NotFound();
        }

        if (category.Experts.Any() || category.ConsultationSessions.Any() || category.CommunityQuestions.Any())
        {
            category.IsActive = false;
            await _context.SaveChangesAsync();
            await _cache.InvalidateDomainCachesAsync();
            TempData["Success"] = $"Danh mục '{category.Name}' đã có dữ liệu liên kết nên được chuyển sang trạng thái Ngưng hoạt động.";
            return RedirectToAction(nameof(Index));
        }

        _context.Categories.Remove(category);
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = $"Đã xóa vĩnh viễn danh mục '{category.Name}'.";
        return RedirectToAction(nameof(Index));
    }
}
