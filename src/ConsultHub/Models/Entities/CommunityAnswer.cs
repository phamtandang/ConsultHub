using System.ComponentModel.DataAnnotations;

namespace ConsultHub.Models.Entities;

public class CommunityAnswer
{
    public int Id { get; set; }

    [Required]
    public int QuestionId { get; set; }
    public CommunityQuestion Question { get; set; } = null!;

    [Required]
    public string AuthorId { get; set; } = string.Empty;
    public ApplicationUser Author { get; set; } = null!;

    [Required(ErrorMessage = "Nội dung trả lời không được để trống")]
    [StringLength(3000, ErrorMessage = "Nội dung trả lời tối đa 3000 ký tự")]
    [Display(Name = "Nội dung trả lời")]
    public string Content { get; set; } = string.Empty;

    [Display(Name = "Phản hồi từ Chuyên gia")]
    public bool IsExpertAnswer { get; set; }

    [Display(Name = "Giải pháp được chấp nhận")]
    public bool IsAccepted { get; set; }

    [Display(Name = "Đã ẩn")]
    public bool IsHidden { get; set; }

    [Display(Name = "Lượt hữu ích")]
    public int Upvotes { get; set; }

    [Display(Name = "Thời gian trả lời")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
