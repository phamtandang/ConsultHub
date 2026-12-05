using System.ComponentModel.DataAnnotations;

namespace ConsultHub.Models.Entities;

public enum QuestionStatus
{
    [Display(Name = "Chờ duyệt")]
    Pending = 0,

    [Display(Name = "Đã duyệt")]
    Approved = 1,

    [Display(Name = "Đã giải quyết")]
    Resolved = 2,

    [Display(Name = "Đã ẩn")]
    Hidden = 3
}

public class CommunityQuestion
{
    public int Id { get; set; }

    [Required]
    public string AuthorId { get; set; } = string.Empty;
    public ApplicationUser Author { get; set; } = null!;

    [Required(ErrorMessage = "Vui lòng chọn danh mục")]
    [Display(Name = "Danh mục")]
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    [Required(ErrorMessage = "Tiêu đề câu hỏi không được để trống")]
    [StringLength(200, ErrorMessage = "Tiêu đề tối đa 200 ký tự")]
    [Display(Name = "Tiêu đề câu hỏi")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nội dung câu hỏi không được để trống")]
    [StringLength(4000, ErrorMessage = "Nội dung tối đa 4000 ký tự")]
    [Display(Name = "Nội dung chi tiết")]
    public string Content { get; set; } = string.Empty;

    [StringLength(200, ErrorMessage = "Thẻ tối đa 200 ký tự")]
    [Display(Name = "Thẻ (phân tách bởi dấu phẩy)")]
    public string? Tags { get; set; }

    [Display(Name = "Lượt xem")]
    public int ViewCount { get; set; }

    [Display(Name = "Trạng thái")]
    public QuestionStatus Status { get; set; } = QuestionStatus.Approved;

    [Display(Name = "Ghim nổi bật")]
    public bool IsPinned { get; set; }

    [Display(Name = "Ngày tạo")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Display(Name = "Cập nhật")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<CommunityAnswer> Answers { get; set; } = new List<CommunityAnswer>();
}
