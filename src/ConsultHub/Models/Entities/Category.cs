using System.ComponentModel.DataAnnotations;

namespace ConsultHub.Models.Entities;

public class Category
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Tên danh mục không được để trống")]
    [StringLength(100, ErrorMessage = "Tên danh mục tối đa 100 ký tự")]
    [Display(Name = "Tên danh mục")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Slug không được để trống")]
    [StringLength(120, ErrorMessage = "Slug tối đa 120 ký tự")]
    [Display(Name = "Đường dẫn (Slug)")]
    public string Slug { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "Mô tả tối đa 500 ký tự")]
    [Display(Name = "Mô tả")]
    public string? Description { get; set; }

    [StringLength(60)]
    [Display(Name = "Biểu tượng (Bootstrap Icon)")]
    public string IconClass { get; set; } = "bi-chat-dots";

    [Range(0, 1000, ErrorMessage = "Thứ tự hiển thị từ 0 đến 1000")]
    [Display(Name = "Thứ tự hiển thị")]
    public int DisplayOrder { get; set; } = 1;

    [Display(Name = "Đang hoạt động")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "Ngày tạo")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ExpertProfile> Experts { get; set; } = new List<ExpertProfile>();
    public ICollection<ConsultationSession> ConsultationSessions { get; set; } = new List<ConsultationSession>();
    public ICollection<CommunityQuestion> CommunityQuestions { get; set; } = new List<CommunityQuestion>();
}
