using System.ComponentModel.DataAnnotations;

namespace ConsultHub.Models.Entities;

public class ConsultationMessage
{
    public int Id { get; set; }

    [Required]
    public int SessionId { get; set; }
    public ConsultationSession Session { get; set; } = null!;

    [Required]
    public string SenderId { get; set; } = string.Empty;
    public ApplicationUser Sender { get; set; } = null!;

    [Required(ErrorMessage = "Nội dung tin nhắn không được để trống")]
    [StringLength(2000, ErrorMessage = "Tin nhắn tối đa 2000 ký tự")]
    [Display(Name = "Nội dung tin nhắn")]
    public string Content { get; set; } = string.Empty;

    [Display(Name = "Thời gian gửi")]
    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    public bool IsRead { get; set; }

    public DateTime? ReadAt { get; set; }

    [StringLength(64)]
    public string? ClientMessageId { get; set; }
}
