using ConsultHub.Data;
using ConsultHub.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Services;

public interface IStatisticsService
{
    Task<PublicStatsDto> GetPublicStatsAsync();
    Task<DashboardStatsData> GetDashboardStatsAsync();
}

public class PublicStatsDto
{
    public int TotalExperts { get; set; }
    public int TotalCategories { get; set; }
    public int CompletedSessions { get; set; }
    public int TotalQuestions { get; set; }
    public DateTime GeneratedAtUtc { get; set; }
}

public class DashboardStatsData
{
    public int TotalUsers { get; set; }
    public int TotalExperts { get; set; }
    public int PendingExperts { get; set; }
    public int TotalCategories { get; set; }
    public int TotalSessions { get; set; }
    public int PendingSessions { get; set; }
    public int InProgressSessions { get; set; }
    public int CompletedSessions { get; set; }
    public int CancelledSessions { get; set; }
    public int TotalQuestions { get; set; }
    public int PendingQuestions { get; set; }
    public int TotalAnswers { get; set; }
    public double AverageExpertRating { get; set; }

    public List<CategoryStatItem> CategoryStats { get; set; } = new();
    public List<MonthlyStatItem> MonthlyTrends { get; set; } = new();
    public List<TopExpertStatItem> TopExperts { get; set; } = new();
    public DateTime ComputedAtUtc { get; set; }
}

public class CategoryStatItem
{
    public string CategoryName { get; set; } = string.Empty;
    public int ExpertCount { get; set; }
    public int SessionCount { get; set; }
    public int QuestionCount { get; set; }
}

public class MonthlyStatItem
{
    public string MonthLabel { get; set; } = string.Empty;
    public int SessionCount { get; set; }
    public int QuestionCount { get; set; }
}

public class TopExpertStatItem
{
    public int ExpertId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public int SessionCount { get; set; }
    public double RatingAverage { get; set; }
    public int TotalReviews { get; set; }
}

public class StatisticsService : IStatisticsService
{
    private readonly ApplicationDbContext _context;

    public StatisticsService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<PublicStatsDto> GetPublicStatsAsync()
    {
        return new PublicStatsDto
        {
            TotalExperts = await _context.ExpertProfiles.CountAsync(e => e.IsApproved),
            TotalCategories = await _context.Categories.CountAsync(c => c.IsActive),
            CompletedSessions = await _context.ConsultationSessions.CountAsync(s => s.Status == ConsultationStatus.Completed),
            TotalQuestions = await _context.CommunityQuestions.CountAsync(q => q.Status != QuestionStatus.Hidden),
            GeneratedAtUtc = DateTime.UtcNow
        };
    }

    public async Task<DashboardStatsData> GetDashboardStatsAsync()
    {
        var totalUsers = await _context.Users.CountAsync();
        var totalExperts = await _context.ExpertProfiles.CountAsync(e => e.IsApproved);
        var pendingExperts = await _context.ExpertProfiles.CountAsync(e => !e.IsApproved);
        var totalCategories = await _context.Categories.CountAsync();

        var totalSessions = await _context.ConsultationSessions.CountAsync();
        var pendingSessions = await _context.ConsultationSessions.CountAsync(s => s.Status == ConsultationStatus.Pending);
        var inProgressSessions = await _context.ConsultationSessions.CountAsync(s => s.Status == ConsultationStatus.InProgress);
        var completedSessions = await _context.ConsultationSessions.CountAsync(s => s.Status == ConsultationStatus.Completed);
        var cancelledSessions = await _context.ConsultationSessions.CountAsync(s => s.Status == ConsultationStatus.Cancelled);

        var totalQuestions = await _context.CommunityQuestions.CountAsync();
        var pendingQuestions = await _context.CommunityQuestions.CountAsync(q => q.Status == QuestionStatus.Pending);
        var totalAnswers = await _context.CommunityAnswers.CountAsync();

        var ratedExperts = await _context.ExpertProfiles
            .Where(e => e.IsApproved && e.TotalReviews > 0)
            .Select(e => e.RatingAverage)
            .ToListAsync();
        var avgRating = ratedExperts.Count > 0 ? Math.Round(ratedExperts.Average(), 2) : 5.0;

        var categoryStats = await _context.Categories
            .OrderBy(c => c.DisplayOrder)
            .Select(c => new CategoryStatItem
            {
                CategoryName = c.Name,
                ExpertCount = c.Experts.Count(e => e.IsApproved),
                SessionCount = c.ConsultationSessions.Count,
                QuestionCount = c.CommunityQuestions.Count
            })
            .ToListAsync();

        var startMonth = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1).AddMonths(-5);
        var sessionsRaw = await _context.ConsultationSessions
            .Where(s => s.CreatedAt >= startMonth)
            .Select(s => s.CreatedAt)
            .ToListAsync();
        var questionsRaw = await _context.CommunityQuestions
            .Where(q => q.CreatedAt >= startMonth)
            .Select(q => q.CreatedAt)
            .ToListAsync();

        var monthlyTrends = new List<MonthlyStatItem>();
        for (int i = 0; i < 6; i++)
        {
            var m = startMonth.AddMonths(i);
            monthlyTrends.Add(new MonthlyStatItem
            {
                MonthLabel = $"T{m.Month}/{m.Year}",
                SessionCount = sessionsRaw.Count(d => d.Year == m.Year && d.Month == m.Month),
                QuestionCount = questionsRaw.Count(d => d.Year == m.Year && d.Month == m.Month)
            });
        }

        var topExperts = await _context.ExpertProfiles
            .Where(e => e.IsApproved)
            .Include(e => e.User)
            .Include(e => e.Category)
            .OrderByDescending(e => e.RatingAverage)
            .ThenByDescending(e => e.ConsultationSessions.Count)
            .Take(5)
            .Select(e => new TopExpertStatItem
            {
                ExpertId = e.Id,
                FullName = e.User.FullName,
                CategoryName = e.Category.Name,
                SessionCount = e.ConsultationSessions.Count,
                RatingAverage = e.RatingAverage,
                TotalReviews = e.TotalReviews
            })
            .ToListAsync();

        return new DashboardStatsData
        {
            TotalUsers = totalUsers,
            TotalExperts = totalExperts,
            PendingExperts = pendingExperts,
            TotalCategories = totalCategories,
            TotalSessions = totalSessions,
            PendingSessions = pendingSessions,
            InProgressSessions = inProgressSessions,
            CompletedSessions = completedSessions,
            CancelledSessions = cancelledSessions,
            TotalQuestions = totalQuestions,
            PendingQuestions = pendingQuestions,
            TotalAnswers = totalAnswers,
            AverageExpertRating = avgRating,
            CategoryStats = categoryStats,
            MonthlyTrends = monthlyTrends,
            TopExperts = topExperts,
            ComputedAtUtc = DateTime.UtcNow
        };
    }
}
