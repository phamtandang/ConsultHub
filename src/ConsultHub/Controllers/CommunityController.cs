using ConsultHub.Data;
using ConsultHub.Models.Entities;
using ConsultHub.Models.ViewModels;
using ConsultHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Controllers;

public class CommunityController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICacheService _cache;

    private const int PageSize = 6;

    public CommunityController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        ICacheService cache)
    {
        _context = context;
        _userManager = userManager;
        _cache = cache;
    }

    [AllowAnonymous]
    public async Task<IActionResult> Index(string? search, int? categoryId, string? statusFilter, string sortBy = "newest", int page = 1)
    {
        var vm = await BuildCommunityListAsync(search, categoryId, statusFilter, sortBy, page);
        return View(vm);
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Filter(string? search, int? categoryId, string? statusFilter, string sortBy = "newest", int page = 1)
    {
        var vm = await BuildCommunityListAsync(search, categoryId, statusFilter, sortBy, page);
        return PartialView("_QuestionListPartial", vm);
    }

    private async Task<CommunityListViewModel> BuildCommunityListAsync(
        string? search,
        int? categoryId,
        string? statusFilter,
        string sortBy,
        int page)
    {
        var categories = await _cache.GetOrCreateMemoryAsync(
            CacheKeys.ActiveCategories,
            () => _context.Categories.Where(c => c.IsActive).OrderBy(c => c.DisplayOrder).AsNoTracking().ToListAsync());

        var currentUserId = _userManager.GetUserId(User);
        var isAdmin = User.IsInRole("Admin");

        var query = _context.CommunityQuestions
            .Include(q => q.Author)
            .Include(q => q.Category)
            .Include(q => q.Answers.Where(a => !a.IsHidden))
            .AsQueryable();

        if (!isAdmin)
        {
            query = query.Where(q =>
                q.Status == QuestionStatus.Approved ||
                q.Status == QuestionStatus.Resolved ||
                (currentUserId != null && q.AuthorId == currentUserId && q.Status != QuestionStatus.Hidden));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(q =>
                q.Title.ToLower().Contains(term) ||
                q.Content.ToLower().Contains(term) ||
                (q.Tags != null && q.Tags.ToLower().Contains(term)));
        }

        if (categoryId.HasValue && categoryId.Value > 0)
        {
            query = query.Where(q => q.CategoryId == categoryId.Value);
        }

        if (statusFilter == "resolved")
        {
            query = query.Where(q => q.Status == QuestionStatus.Resolved);
        }
        else if (statusFilter == "unanswered")
        {
            query = query.Where(q => !q.Answers.Any(a => !a.IsHidden));
        }

        query = sortBy switch
        {
            "views" => query.OrderByDescending(q => q.IsPinned).ThenByDescending(q => q.ViewCount),
            "answers" => query.OrderByDescending(q => q.IsPinned).ThenByDescending(q => q.Answers.Count(a => !a.IsHidden)),
            _ => query.OrderByDescending(q => q.IsPinned).ThenByDescending(q => q.CreatedAt)
        };

        var totalCount = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var items = await query
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .AsNoTracking()
            .ToListAsync();

        return new CommunityListViewModel
        {
            Questions = items,
            Categories = categories,
            Search = search,
            CategoryId = categoryId,
            StatusFilter = statusFilter,
            SortBy = sortBy,
            CurrentPage = page,
            TotalPages = totalPages,
            TotalCount = totalCount
        };
    }

    [AllowAnonymous]
    public async Task<IActionResult> Details(int id)
    {
        var question = await _context.CommunityQuestions
            .Include(q => q.Author)
            .Include(q => q.Category)
            .Include(q => q.Answers.Where(a => !a.IsHidden))
                .ThenInclude(a => a.Author)
            .FirstOrDefaultAsync(q => q.Id == id);

        if (question == null) return NotFound();

        var currentUserId = _userManager.GetUserId(User);
        var isAdmin = User.IsInRole("Admin");

        if (question.Status == QuestionStatus.Hidden && !isAdmin)
        {
            return NotFound();
        }
        if (question.Status == QuestionStatus.Pending && !isAdmin && question.AuthorId != currentUserId)
        {
            return NotFound();
        }

        question.ViewCount++;
        await _context.SaveChangesAsync();

        var answers = question.Answers
            .OrderByDescending(a => a.IsAccepted)
            .ThenByDescending(a => a.IsExpertAnswer)
            .ThenByDescending(a => a.Upvotes)
            .ThenBy(a => a.CreatedAt)
            .ToList();

        var vm = new CommunityDetailsViewModel
        {
            Question = question,
            Answers = answers,
            CanAcceptAnswer = currentUserId != null && (question.AuthorId == currentUserId || isAdmin),
            CanEditOrDelete = currentUserId != null && (question.AuthorId == currentUserId || isAdmin)
        };

        return View(vm);
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        ViewBag.Categories = await _context.Categories.Where(c => c.IsActive).OrderBy(c => c.DisplayOrder).ToListAsync();
        return View(new CommunityQuestion());
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Create(CommunityQuestion model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();

        ViewBag.Categories = await _context.Categories.Where(c => c.IsActive).OrderBy(c => c.DisplayOrder).ToListAsync();

        ModelState.Remove(nameof(CommunityQuestion.AuthorId));
        ModelState.Remove(nameof(CommunityQuestion.Author));
        ModelState.Remove(nameof(CommunityQuestion.Category));

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        model.AuthorId = user.Id;
        model.Title = model.Title.Trim();
        model.Content = model.Content.Trim();
        model.Tags = model.Tags?.Trim();
        model.Status = QuestionStatus.Approved;
        model.CreatedAt = DateTime.UtcNow;
        model.UpdatedAt = DateTime.UtcNow;

        _context.CommunityQuestions.Add(model);
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = "Đã đăng câu hỏi cộng đồng thành công!";
        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var question = await _context.CommunityQuestions.FindAsync(id);
        if (question == null) return NotFound();

        var currentUserId = _userManager.GetUserId(User);
        if (question.AuthorId != currentUserId && !User.IsInRole("Admin")) return Forbid();

        ViewBag.Categories = await _context.Categories.Where(c => c.IsActive).OrderBy(c => c.DisplayOrder).ToListAsync();
        return View(question);
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Edit(int id, CommunityQuestion model)
    {
        if (id != model.Id) return BadRequest();

        var existing = await _context.CommunityQuestions.FindAsync(id);
        if (existing == null) return NotFound();

        var currentUserId = _userManager.GetUserId(User);
        if (existing.AuthorId != currentUserId && !User.IsInRole("Admin")) return Forbid();

        ViewBag.Categories = await _context.Categories.Where(c => c.IsActive).OrderBy(c => c.DisplayOrder).ToListAsync();

        ModelState.Remove(nameof(CommunityQuestion.AuthorId));
        ModelState.Remove(nameof(CommunityQuestion.Author));
        ModelState.Remove(nameof(CommunityQuestion.Category));

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        existing.Title = model.Title.Trim();
        existing.Content = model.Content.Trim();
        existing.CategoryId = model.CategoryId;
        existing.Tags = model.Tags?.Trim();
        existing.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = "Đã cập nhật câu hỏi thành công.";
        return RedirectToAction(nameof(Details), new { id = existing.Id });
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var question = await _context.CommunityQuestions.FindAsync(id);
        if (question == null) return NotFound();

        var currentUserId = _userManager.GetUserId(User);
        if (question.AuthorId != currentUserId && !User.IsInRole("Admin")) return Forbid();

        _context.CommunityQuestions.Remove(question);
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        TempData["Success"] = "Đã xóa câu hỏi.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> PostAnswer(int questionId, string content)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var question = await _context.CommunityQuestions.FindAsync(questionId);
        if (question == null || question.Status == QuestionStatus.Hidden) return NotFound();

        if (string.IsNullOrWhiteSpace(content) || content.Trim().Length > 3000)
        {
            return BadRequest("Nội dung phản hồi không hợp lệ (1–3000 ký tự).");
        }

        var isExpertOrAdmin = User.IsInRole("Expert") || User.IsInRole("Admin");

        var answer = new CommunityAnswer
        {
            QuestionId = question.Id,
            AuthorId = user.Id,
            Content = content.Trim(),
            IsExpertAnswer = isExpertOrAdmin,
            CreatedAt = DateTime.UtcNow
        };

        _context.CommunityAnswers.Add(answer);
        question.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        var answers = await _context.CommunityAnswers
            .Where(a => a.QuestionId == questionId && !a.IsHidden)
            .Include(a => a.Author)
            .OrderByDescending(a => a.IsAccepted)
            .ThenByDescending(a => a.IsExpertAnswer)
            .ThenByDescending(a => a.Upvotes)
            .ThenBy(a => a.CreatedAt)
            .AsNoTracking()
            .ToListAsync();

        ViewBag.CanAcceptAnswer = question.AuthorId == user.Id || User.IsInRole("Admin");
        ViewBag.QuestionId = question.Id;
        return PartialView("_AnswerListPartial", answers);
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> UpvoteAnswer(int answerId)
    {
        var answer = await _context.CommunityAnswers.FindAsync(answerId);
        if (answer == null || answer.IsHidden) return NotFound();

        answer.Upvotes++;
        await _context.SaveChangesAsync();

        return Json(new { success = true, upvotes = answer.Upvotes });
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> AcceptAnswer(int answerId)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var answer = await _context.CommunityAnswers
            .Include(a => a.Question)
            .FirstOrDefaultAsync(a => a.Id == answerId);

        if (answer == null) return NotFound();

        if (answer.Question.AuthorId != user.Id && !User.IsInRole("Admin"))
        {
            return Forbid();
        }

        var siblings = await _context.CommunityAnswers
            .Where(a => a.QuestionId == answer.QuestionId)
            .ToListAsync();

        foreach (var s in siblings)
        {
            s.IsAccepted = s.Id == answer.Id;
        }

        answer.Question.Status = QuestionStatus.Resolved;
        answer.Question.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        await _cache.InvalidateDomainCachesAsync();

        var updated = await _context.CommunityAnswers
            .Where(a => a.QuestionId == answer.QuestionId && !a.IsHidden)
            .Include(a => a.Author)
            .OrderByDescending(a => a.IsAccepted)
            .ThenByDescending(a => a.IsExpertAnswer)
            .ThenByDescending(a => a.Upvotes)
            .ThenBy(a => a.CreatedAt)
            .AsNoTracking()
            .ToListAsync();

        ViewBag.CanAcceptAnswer = true;
        ViewBag.QuestionId = answer.QuestionId;
        return PartialView("_AnswerListPartial", updated);
    }
}
