using System.ComponentModel.DataAnnotations;

namespace ConsultHub.Models.Entities;

public class ExpertReview
{
    public int Id { get; set; }

    [Required]
    public int SessionId { get; set; }
    public ConsultationSession Session { get; set; } = null!;

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    [Required]
    public int ExpertProfileId { get; set; }
    public ExpertProfile ExpertProfile { get; set; } = null!;

    [Range(1, 5, ErrorMessage = "Số sao đánh giá phải từ 1 đến 5")]
    [Display(Name = "Điểm đánh giá")]
    public int Rating { get; set; }

    [StringLength(1000, ErrorMessage = "Nhận xét tối đa 1000 ký tự")]
    [Display(Name = "Nhận xét")]
    public string? Comment { get; set; }

    [Display(Name = "Đã ẩn")]
    public bool IsHidden { get; set; }

    [Display(Name = "Ngày đánh giá")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
