using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ConsultHub.Models.Entities;

public class ExpertProfile
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    [Required(ErrorMessage = "Vui lòng chọn lĩnh vực chuyên môn")]
    [Display(Name = "Lĩnh vực tư vấn")]
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    [Required(ErrorMessage = "Chức danh không được để trống")]
    [StringLength(120, ErrorMessage = "Chức danh tối đa 120 ký tự")]
    [Display(Name = "Chức danh")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Đơn vị công tác không được để trống")]
    [StringLength(150, ErrorMessage = "Đơn vị công tác tối đa 150 ký tự")]
    [Display(Name = "Đơn vị công tác")]
    public string Organization { get; set; } = string.Empty;

    [Range(0, 60, ErrorMessage = "Số năm kinh nghiệm phải từ 0 đến 60")]
    [Display(Name = "Số năm kinh nghiệm")]
    public int YearsOfExperience { get; set; }

    [Required(ErrorMessage = "Chuyên môn chi tiết không được để trống")]
    [StringLength(300, ErrorMessage = "Chuyên môn chi tiết tối đa 300 ký tự")]
    [Display(Name = "Chuyên môn chi tiết")]
    public string Specialty { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "Tiểu sử tối đa 2000 ký tự")]
    [Display(Name = "Tiểu sử & Kinh nghiệm")]
    public string? Bio { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    [Range(0, 50000000, ErrorMessage = "Phí tư vấn không hợp lệ")]
    [Display(Name = "Phí tư vấn (VNĐ)")]
    public decimal ConsultationFee { get; set; }

    [Display(Name = "Đã duyệt")]
    public bool IsApproved { get; set; }

    [Display(Name = "Sẵn sàng nhận lịch")]
    public bool IsAvailable { get; set; } = true;

    [Display(Name = "Điểm đánh giá TB")]
    public double RatingAverage { get; set; }

    [Display(Name = "Tổng lượt đánh giá")]
    public int TotalReviews { get; set; }

    [Display(Name = "Ngày tạo")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ConsultationSession> ConsultationSessions { get; set; } = new List<ConsultationSession>();
    public ICollection<ExpertReview> Reviews { get; set; } = new List<ExpertReview>();
}
