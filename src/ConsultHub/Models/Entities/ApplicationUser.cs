using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace ConsultHub.Models.Entities;

public class ApplicationUser : IdentityUser
{
    [Required(ErrorMessage = "Họ và tên không được để trống")]
    [StringLength(100, ErrorMessage = "Họ và tên tối đa 100 ký tự")]
    [Display(Name = "Họ và tên")]
    public string FullName { get; set; } = string.Empty;

    [StringLength(300)]
    [Display(Name = "Ảnh đại diện")]
    public string? AvatarUrl { get; set; }

    [StringLength(500)]
    [Display(Name = "Giới thiệu bản thân")]
    public string? Bio { get; set; }

    [Display(Name = "Trạng thái hoạt động")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "Ngày tạo")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ExpertProfile? ExpertProfile { get; set; }
    public ICollection<ConsultationSession> ConsultationSessions { get; set; } = new List<ConsultationSession>();
    public ICollection<ConsultationMessage> ConsultationMessages { get; set; } = new List<ConsultationMessage>();
    public ICollection<CommunityQuestion> CommunityQuestions { get; set; } = new List<CommunityQuestion>();
    public ICollection<CommunityAnswer> CommunityAnswers { get; set; } = new List<CommunityAnswer>();
    public ICollection<ExpertReview> ExpertReviews { get; set; } = new List<ExpertReview>();
}
