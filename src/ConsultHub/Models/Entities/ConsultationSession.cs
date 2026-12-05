using System.ComponentModel.DataAnnotations;

namespace ConsultHub.Models.Entities;

public enum ConsultationStatus
{
    [Display(Name = "Chờ xác nhận")]
    Pending = 0,

    [Display(Name = "Đang tư vấn")]
    InProgress = 1,

    [Display(Name = "Hoàn thành")]
    Completed = 2,

    [Display(Name = "Đã hủy")]
    Cancelled = 3
}

public class ConsultationSession
{
    public int Id { get; set; }

    [Required]
    [StringLength(30)]
    [Display(Name = "Mã phiên tư vấn")]
    public string Code { get; set; } = string.Empty;

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    [Required]
    [Display(Name = "Chuyên gia")]
    public int ExpertProfileId { get; set; }
    public ExpertProfile ExpertProfile { get; set; } = null!;

    [Required]
    [Display(Name = "Danh mục")]
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    [Required(ErrorMessage = "Chủ đề tư vấn không được để trống")]
    [StringLength(200, ErrorMessage = "Chủ đề tối đa 200 ký tự")]
    [Display(Name = "Chủ đề cần tư vấn")]
    public string Subject { get; set; } = string.Empty;

    [Required(ErrorMessage = "Mô tả chi tiết không được để trống")]
    [StringLength(2000, ErrorMessage = "Mô tả tối đa 2000 ký tự")]
    [Display(Name = "Nội dung chi tiết")]
    public string Description { get; set; } = string.Empty;

    [Display(Name = "Thời gian hẹn")]
    public DateTime ScheduledAt { get; set; } = DateTime.UtcNow.AddDays(1);

    [Display(Name = "Trạng thái")]
    public ConsultationStatus Status { get; set; } = ConsultationStatus.Pending;

    [Display(Name = "Ưu tiên khẩn cấp")]
    public bool IsUrgent { get; set; }

    [Display(Name = "Ngày tạo")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Display(Name = "Cập nhật lần cuối")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ConsultationMessage> Messages { get; set; } = new List<ConsultationMessage>();
    public ExpertReview? Review { get; set; }
}
