using System.Diagnostics;
using ConsultHub.Data;
using ConsultHub.Models;
using ConsultHub.Models.Entities;
using ConsultHub.Models.ViewModels;
using ConsultHub.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Controllers;

public class HomeController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICacheService _cache;
    private readonly IStatisticsService _stats;

    public HomeController(
        ApplicationDbContext context,
        ICacheService cache,
        IStatisticsService stats)
    {
        _context = context;
        _cache = cache;
        _stats = stats;
    }

    public async Task<IActionResult> Index()
    {
        var categories = await _cache.GetOrCreateMemoryAsync(
            CacheKeys.ActiveCategories,
            () => _context.Categories
                .Where(c => c.IsActive)
                .OrderBy(c => c.DisplayOrder)
                .Include(c => c.Experts.Where(e => e.IsApproved))
                .Include(c => c.CommunityQuestions.Where(q => q.Status != QuestionStatus.Hidden))
                .AsNoTracking()
                .ToListAsync());

        var topExperts = await _cache.GetOrCreateMemoryAsync(
            CacheKeys.TopExperts,
            () => _context.ExpertProfiles
                .Where(e => e.IsApproved && e.IsAvailable)
                .Include(e => e.User)
                .Include(e => e.Category)
                .OrderByDescending(e => e.RatingAverage)
                .ThenByDescending(e => e.YearsOfExperience)
                .Take(6)
                .AsNoTracking()
                .ToListAsync());

        var latestQuestions = await _context.CommunityQuestions
            .Where(q => q.Status == QuestionStatus.Approved || q.Status == QuestionStatus.Resolved)
            .Include(q => q.Author)
            .Include(q => q.Category)
            .Include(q => q.Answers.Where(a => !a.IsHidden))
            .OrderByDescending(q => q.IsPinned)
            .ThenByDescending(q => q.CreatedAt)
            .Take(5)
            .AsNoTracking()
            .ToListAsync();

        var publicStats = await _cache.GetOrCreateMemoryAsync(
            CacheKeys.PublicStats,
            () => _stats.GetPublicStatsAsync(),
            absoluteExpiration: TimeSpan.FromMinutes(3));

        // Read recently viewed expert IDs from Session
        var recentIdsCsv = HttpContext.Session.GetString("RecentExpertIds");
        var recentExperts = new List<ExpertProfile>();
        if (!string.IsNullOrWhiteSpace(recentIdsCsv))
        {
            var ids = recentIdsCsv
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s, out var id) ? id : 0)
                .Where(id => id > 0)
                .Distinct()
                .Take(4)
                .ToList();

            if (ids.Count > 0)
            {
                var found = await _context.ExpertProfiles
                    .Where(e => ids.Contains(e.Id) && e.IsApproved)
                    .Include(e => e.User)
                    .Include(e => e.Category)
                    .AsNoTracking()
                    .ToListAsync();

                recentExperts = ids
                    .Select(id => found.FirstOrDefault(f => f.Id == id))
                    .Where(e => e != null)
                    .Cast<ExpertProfile>()
                    .ToList();
            }
        }

        var vm = new HomeViewModel
        {
            Categories = categories,
            TopExperts = topExperts,
            LatestQuestions = latestQuestions,
            RecentlyViewedExperts = recentExperts,
            Stats = publicStats
        };

        return View(vm);
    }

    [ResponseCache(Duration = 60, Location = ResponseCacheLocation.Client)]
    public IActionResult About()
    {
        return View();
    }

    [HttpGet]
    [ResponseCache(CacheProfileName = "Public30")]
    public async Task<IActionResult> PublicStats()
    {
        var dto = await _cache.GetOrCreateMemoryAsync(
            CacheKeys.PublicStats,
            () => _stats.GetPublicStatsAsync(),
            absoluteExpiration: TimeSpan.FromSeconds(30));

        return Json(dto);
    }

    public IActionResult Privacy() => RedirectToAction(nameof(About));

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
