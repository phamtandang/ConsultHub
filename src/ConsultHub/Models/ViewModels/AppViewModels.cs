using System.ComponentModel.DataAnnotations;
using ConsultHub.Models.Entities;
using ConsultHub.Services;

namespace ConsultHub.Models.ViewModels;

public class HomeViewModel
{
    public List<Category> Categories { get; set; } = new();
    public List<ExpertProfile> TopExperts { get; set; } = new();
    public List<CommunityQuestion> LatestQuestions { get; set; } = new();
    public List<ExpertProfile> RecentlyViewedExperts { get; set; } = new();
    public PublicStatsDto Stats { get; set; } = new();
}

public class RegisterViewModel
{
    [Required(ErrorMessage = "Họ và tên không được để trống")]
    [StringLength(100, ErrorMessage = "Họ và tên tối đa 100 ký tự")]
    [Display(Name = "Họ và tên")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email không được để trống")]
    [EmailAddress(ErrorMessage = "Email không đúng định dạng")]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Mật khẩu không được để trống")]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "Mật khẩu phải có từ 6 đến 100 ký tự")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng xác nhận mật khẩu")]
    [DataType(DataType.Password)]
    [Compare("Password", ErrorMessage = "Mật khẩu xác nhận không khớp")]
    [Display(Name = "Xác nhận mật khẩu")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class LoginViewModel
{
    [Required(ErrorMessage = "Email không được để trống")]
    [EmailAddress(ErrorMessage = "Email không đúng định dạng")]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Mật khẩu không được để trống")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu")]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Ghi nhớ đăng nhập")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class ProfileViewModel
{
    public string Email { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Họ và tên không được để trống")]
    [StringLength(100)]
    [Display(Name = "Họ và tên")]
    public string FullName { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Số điện thoại không hợp lệ")]
    [Display(Name = "Số điện thoại")]
    public string? PhoneNumber { get; set; }

    [StringLength(500)]
    [Display(Name = "Giới thiệu bản thân")]
    public string? Bio { get; set; }

    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu hiện tại")]
    public string? CurrentPassword { get; set; }

    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "Mật khẩu mới tối thiểu 6 ký tự")]
    [Display(Name = "Mật khẩu mới")]
    public string? NewPassword { get; set; }
}

public class ExpertListViewModel
{
    public List<ExpertProfile> Experts { get; set; } = new();
    public List<Category> Categories { get; set; } = new();
    public string? Search { get; set; }
    public int? CategoryId { get; set; }
    public int? MinYears { get; set; }
    public string SortBy { get; set; } = "rating";
    public int CurrentPage { get; set; } = 1;
    public int TotalPages { get; set; } = 1;
    public int TotalCount { get; set; }
    public bool IncludePendingForAdmin { get; set; }
}

public class ExpertFormViewModel
{
    public int Id { get; set; }

    [Display(Name = "Tài khoản người dùng")]
    public string? UserId { get; set; }

    [Required(ErrorMessage = "Họ và tên không được để trống")]
    [StringLength(100)]
    [Display(Name = "Họ và tên chuyên gia")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email không được để trống")]
    [EmailAddress(ErrorMessage = "Email không hợp lệ")]
    [Display(Name = "Email liên hệ / đăng nhập")]
    public string Email { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu khởi tạo (nếu tạo mới)")]
    public string? Password { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn lĩnh vực")]
    [Display(Name = "Lĩnh vực tư vấn")]
    public int CategoryId { get; set; }

    [Required(ErrorMessage = "Chức danh không được để trống")]
    [StringLength(120)]
    [Display(Name = "Chức danh")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Đơn vị công tác không được để trống")]
    [StringLength(150)]
    [Display(Name = "Đơn vị công tác")]
    public string Organization { get; set; } = string.Empty;

    [Range(0, 60)]
    [Display(Name = "Số năm kinh nghiệm")]
    public int YearsOfExperience { get; set; }

    [Required(ErrorMessage = "Chuyên môn chi tiết không được để trống")]
    [StringLength(300)]
    [Display(Name = "Chuyên môn chi tiết")]
    public string Specialty { get; set; } = string.Empty;

    [StringLength(2000)]
    [Display(Name = "Tiểu sử & Kinh nghiệm")]
    public string? Bio { get; set; }

    [Range(0, 50000000)]
    [Display(Name = "Phí tư vấn (VNĐ, nhập 0 nếu miễn phí)")]
    public decimal ConsultationFee { get; set; }

    [Display(Name = "Đã phê duyệt")]
    public bool IsApproved { get; set; } = true;

    [Display(Name = "Sẵn sàng nhận lịch")]
    public bool IsAvailable { get; set; } = true;

    public List<Category> Categories { get; set; } = new();
}

public class ConsultationCreateViewModel
{
    [Required(ErrorMessage = "Vui lòng chọn chuyên gia")]
    [Display(Name = "Chuyên gia tư vấn")]
    public int ExpertProfileId { get; set; }

    [Required(ErrorMessage = "Chủ đề không được để trống")]
    [StringLength(200)]
    [Display(Name = "Chủ đề cần tư vấn")]
    public string Subject { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nội dung chi tiết không được để trống")]
    [StringLength(2000)]
    [Display(Name = "Mô tả vấn đề / câu hỏi")]
    public string Description { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng chọn thời gian hẹn")]
    [Display(Name = "Thời gian mong muốn")]
    public DateTime ScheduledAt { get; set; } = DateTime.Now.AddDays(1);

    [Display(Name = "Đánh dấu ưu tiên khẩn cấp")]
    public bool IsUrgent { get; set; }

    public List<ExpertProfile> Experts { get; set; } = new();
}

public class ConsultationListItemViewModel
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string UserFullName { get; set; } = string.Empty;
    public string ExpertFullName { get; set; } = string.Empty;
    public string CounterpartyName { get; set; } = string.Empty;
    public string? LastMessagePreview { get; set; }
    public string? LastMessageSenderName { get; set; }
    public DateTime ScheduledAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public ConsultationStatus Status { get; set; }
    public bool IsUrgent { get; set; }
    public bool IsCurrentUserExpert { get; set; }
    public int MessageCount { get; set; }
    public int UnreadCount { get; set; }
}

public class ConsultationInboxViewModel
{
    public List<ConsultationListItemViewModel> Rooms { get; set; } = new();
    public ConsultationStatus? StatusFilter { get; set; }
    public string? Search { get; set; }
    public bool UnreadOnly { get; set; }
    public int TotalCount { get; set; }
    public int WaitingCount { get; set; }
    public int ActiveCount { get; set; }
    public int UnreadRoomCount { get; set; }
    public int TotalUnreadMessages { get; set; }
}

public class ConsultationDetailsViewModel
{
    public ConsultationSession Session { get; set; } = null!;
    public IReadOnlyList<ChatMessageDto> Messages { get; set; } = Array.Empty<ChatMessageDto>();
    public IReadOnlyList<ConsultationListItemViewModel> SidebarRooms { get; set; } = Array.Empty<ConsultationListItemViewModel>();
    public bool HasMoreMessages { get; set; }
    public int? NextBeforeId { get; set; }
    public string CurrentUserId { get; set; } = string.Empty;
    public string CurrentUserFullName { get; set; } = string.Empty;
    public bool CanManageStatus { get; set; }
    public bool CanCancel { get; set; }
    public bool CanReview { get; set; }
}

public class ExpertCalendarEventDto
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public DateTime ScheduledAtUtc { get; set; }
    public string LocalTimeLabel { get; set; } = string.Empty;
    public string LocalDateIso { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public bool IsUrgent { get; set; }
    public int UnreadCount { get; set; }
}

public class ExpertCalendarDayDto
{
    public string DateIso { get; set; } = string.Empty;
    public string DayName { get; set; } = string.Empty;
    public int DayNumber { get; set; }
    public string MonthLabel { get; set; } = string.Empty;
    public bool IsToday { get; set; }
    public List<ExpertCalendarEventDto> Events { get; set; } = new();
}

public class ExpertDashboardViewModel
{
    public string ExpertFullName { get; set; } = string.Empty;
    public string Specialty { get; set; } = string.Empty;
    public double RatingAverage { get; set; }
    public int TotalReviews { get; set; }

    // Zone 1: Productivity KPIs (100% real DB aggregates)
    public int TodayRemainingCount { get; set; }
    public int TodayTotalCount { get; set; }
    public int TodayUrgentCount { get; set; }
    public int Last7DaysConsultedCount { get; set; }
    public int ThisWeekScheduledCount { get; set; }
    public int TotalConsultedAllTime { get; set; }
    public int CompletedAllTime { get; set; }
    public int InProgressAllTime { get; set; }
    public int PendingAllTime { get; set; }

    // Zone 2: Outlook-style Weekly Calendar
    public string WeekStartIso { get; set; } = string.Empty;
    public string WeekEndIso { get; set; } = string.Empty;
    public string WeekRangeLabel { get; set; } = string.Empty;
    public string PrevWeekStartIso { get; set; } = string.Empty;
    public string NextWeekStartIso { get; set; } = string.Empty;
    public string CurrentWeekStartIso { get; set; } = string.Empty;
    public List<ExpertCalendarDayDto> Days { get; set; } = new();
}

public class CommunityListViewModel
{
    public List<CommunityQuestion> Questions { get; set; } = new();
    public List<Category> Categories { get; set; } = new();
    public string? Search { get; set; }
    public int? CategoryId { get; set; }
    public string? StatusFilter { get; set; }
    public string SortBy { get; set; } = "newest";
    public int CurrentPage { get; set; } = 1;
    public int TotalPages { get; set; } = 1;
    public int TotalCount { get; set; }
}

public class CommunityDetailsViewModel
{
    public CommunityQuestion Question { get; set; } = null!;
    public List<CommunityAnswer> Answers { get; set; } = new();
    public bool CanAcceptAnswer { get; set; }
    public bool CanEditOrDelete { get; set; }
}

public class AdminDashboardViewModel
{
    public DashboardStatsData Stats { get; set; } = new();
    public bool IsCacheHit { get; set; }
    public double ElapsedMs { get; set; }
    public string CacheLayer { get; set; } = string.Empty;
    public IReadOnlyList<NotificationRecord> RecentNotifications { get; set; } = Array.Empty<NotificationRecord>();
    public NotificationQueueMetrics? QueueMetrics { get; set; }
    public InfrastructureStatus? Infrastructure { get; set; }
}

public class AdminModerationViewModel
{
    public List<CommunityQuestion> Questions { get; set; } = new();
    public List<CommunityAnswer> Answers { get; set; } = new();
    public List<ExpertReview> Reviews { get; set; } = new();
}

public class AdminUserItemViewModel
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = "User";
    public bool IsLockedOut { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}
