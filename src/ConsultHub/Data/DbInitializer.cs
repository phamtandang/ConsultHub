using ConsultHub.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ConsultHub.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        // 1. Seed Roles
        string[] roles = ["Admin", "Expert", "User"];
        foreach (var roleName in roles)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole(roleName));
            }
        }

        // 2. Seed Users
        var adminUser = await EnsureUserAsync(userManager, "admin@consulthub.vn", "Admin@123", "Nguyễn Minh Quân",
            "Quản trị viên hệ thống ConsultHub.", "Admin");

        var expertItUser = await EnsureUserAsync(userManager, "expert.it@consulthub.vn", "Expert@123", "TS. Trần Hoàng Nam",
            "Chuyên gia Kiến trúc phần mềm .NET & Cloud, 12 năm kinh nghiệm.", "Expert");

        var expertCareerUser = await EnsureUserAsync(userManager, "expert.career@consulthub.vn", "Expert@123", "ThS. Lê Thu Hà",
            "Cố vấn hướng nghiệp & phát triển năng lực sinh viên CNTT.", "Expert");

        var expertPsychUser = await EnsureUserAsync(userManager, "expert.psych@consulthub.vn", "Expert@123", "ThS. Phạm Ngọc Anh",
            "Chuyên gia tham vấn tâm lý học đường và cân bằng cuộc sống.", "Expert");

        var expertLegalUser = await EnsureUserAsync(userManager, "expert.legal@consulthub.vn", "Expert@123", "Luật sư Đỗ Quốc Bảo",
            "Tư vấn pháp lý doanh nghiệp khởi nghiệp, hợp đồng lao động & sở hữu trí tuệ.", "Expert");

        var expertFinanceUser = await EnsureUserAsync(userManager, "expert.finance@consulthub.vn", "Expert@123", "CFA Vũ Thanh Tùng",
            "Chuyên gia hoạch định tài chính cá nhân và quản trị rủi ro đầu tư.", "Expert");

        var expertPendingUser = await EnsureUserAsync(userManager, "expert.pending@consulthub.vn", "Expert@123", "KS. Bùi Văn Đức",
            "Kỹ sư An toàn thông tin đang chờ xét duyệt hồ sơ chuyên gia.", "User");

        var user1 = await EnsureUserAsync(userManager, "user1@consulthub.vn", "User@123", "Nguyễn Thị Mai Linh",
            "Sinh viên năm 3 Khoa Công nghệ Thông tin.", "User");

        var user2 = await EnsureUserAsync(userManager, "user2@consulthub.vn", "User@123", "Hoàng Tuấn Kiệt",
            "Lập trình viên Junior đang tìm hiểu về kiến trúc hệ thống.", "User");

        var user3 = await EnsureUserAsync(userManager, "user3@consulthub.vn", "User@123", "Phạm Gia Huy",
            "Nhà sáng lập startup công nghệ giai đoạn đầu.", "User");

        // 3. Seed Categories
        if (!await context.Categories.AnyAsync())
        {
            var categories = new List<Category>
            {
                new()
                {
                    Name = "Công nghệ Thông tin",
                    Slug = "cong-nghe-thong-tin",
                    Description = "Tư vấn kiến trúc phần mềm, ASP.NET Core, cơ sở dữ liệu, Cloud & bảo mật ứng dụng.",
                    IconClass = "bi-cpu",
                    DisplayOrder = 1,
                    IsActive = true
                },
                new()
                {
                    Name = "Hướng nghiệp & Giáo dục",
                    Slug = "huong-nghiep-giao-duc",
                    Description = "Định hướng nghề nghiệp, chuẩn bị CV/phỏng vấn, lộ trình học tập và nghiên cứu khoa học.",
                    IconClass = "bi-mortarboard",
                    DisplayOrder = 2,
                    IsActive = true
                },
                new()
                {
                    Name = "Tâm lý & Đời sống",
                    Slug = "tam-ly-doi-song",
                    Description = "Tham vấn tâm lý, quản lý căng thẳng học tập/công việc và kỹ năng giao tiếp.",
                    IconClass = "bi-heart-pulse",
                    DisplayOrder = 3,
                    IsActive = true
                },
                new()
                {
                    Name = "Pháp lý & Doanh nghiệp",
                    Slug = "phap-ly-doanh-nghiep",
                    Description = "Tư vấn thành lập doanh nghiệp, hợp đồng lao động, bản quyền phần mềm & quy định pháp luật.",
                    IconClass = "bi-bank",
                    DisplayOrder = 4,
                    IsActive = true
                },
                new()
                {
                    Name = "Tài chính Cá nhân",
                    Slug = "tai-chinh-ca-nhan",
                    Description = "Quản lý chi tiêu, lập quỹ dự phòng, thuế thu nhập và kế hoạch tài chính dài hạn.",
                    IconClass = "bi-cash-coin",
                    DisplayOrder = 5,
                    IsActive = true
                }
            };
            context.Categories.AddRange(categories);
            await context.SaveChangesAsync();
        }

        var catIt = await context.Categories.FirstAsync(c => c.Slug == "cong-nghe-thong-tin");
        var catCareer = await context.Categories.FirstAsync(c => c.Slug == "huong-nghiep-giao-duc");
        var catPsych = await context.Categories.FirstAsync(c => c.Slug == "tam-ly-doi-song");
        var catLegal = await context.Categories.FirstAsync(c => c.Slug == "phap-ly-doanh-nghiep");
        var catFinance = await context.Categories.FirstAsync(c => c.Slug == "tai-chinh-ca-nhan");

        // 4. Seed Expert Profiles
        if (!await context.ExpertProfiles.AnyAsync())
        {
            var experts = new List<ExpertProfile>
            {
                new()
                {
                    UserId = expertItUser.Id,
                    CategoryId = catIt.Id,
                    Title = "Kiến trúc sư Giải pháp .NET & Cloud",
                    Organization = "Viện Công nghệ Phần mềm Hà Nội",
                    YearsOfExperience = 12,
                    Specialty = "ASP.NET Core MVC, Entity Framework Core, Tối ưu Caching & Bảo mật Web",
                    Bio = "Hơn 12 năm thiết kế hệ thống web quy mô lớn trên nền tảng Microsoft .NET, hướng dẫn nhiều đồ án sinh viên đạt giải nghiên cứu khoa học.",
                    ConsultationFee = 0,
                    IsApproved = true,
                    IsAvailable = true
                },
                new()
                {
                    UserId = expertCareerUser.Id,
                    CategoryId = catCareer.Id,
                    Title = "Chuyên gia Tư vấn Hướng nghiệp CNTT",
                    Organization = "Trung tâm Kết nối Việc làm Đại học",
                    YearsOfExperience = 8,
                    Specialty = "Review CV kỹ thuật, Phỏng vấn thử, Lộ trình thực tập & Junior Developer",
                    Bio = "Đã đồng hành cùng hơn 1.500 sinh viên ngành CNTT xây dựng hồ sơ năng lực và ứng tuyển thành công tại các doanh nghiệp công nghệ.",
                    ConsultationFee = 150000,
                    IsApproved = true,
                    IsAvailable = true
                },
                new()
                {
                    UserId = expertPsychUser.Id,
                    CategoryId = catPsych.Id,
                    Title = "Thạc sĩ Tâm lý Tham vấn",
                    Organization = "Trung tâm Tham vấn Tâm lý An Nhiên",
                    YearsOfExperience = 7,
                    Specialty = "Áp lực thi cử, Quản lý lo âu, Cân bằng học tập và cuộc sống",
                    Bio = "Tốt nghiệp Thạc sĩ Tâm lý học lâm sàng, chuyên hỗ trợ sinh viên và người trẻ vượt qua khủng hoảng tâm lý và áp lực deadline.",
                    ConsultationFee = 200000,
                    IsApproved = true,
                    IsAvailable = true
                },
                new()
                {
                    UserId = expertLegalUser.Id,
                    CategoryId = catLegal.Id,
                    Title = "Luật sư Tư vấn Doanh nghiệp & SHTT",
                    Organization = "Công ty Luật Minh Tâm & Cộng sự",
                    YearsOfExperience = 10,
                    Specialty = "Bản quyền phần mềm, Hợp đồng lao động, Pháp lý Startup công nghệ",
                    Bio = "Thành viên Đoàn Luật sư TP. Hà Nội, cố vấn pháp lý cho nhiều dự án khởi nghiệp và sản phẩm phần mềm tại Việt Nam.",
                    ConsultationFee = 300000,
                    IsApproved = true,
                    IsAvailable = true
                },
                new()
                {
                    UserId = expertFinanceUser.Id,
                    CategoryId = catFinance.Id,
                    Title = "Cố vấn Tài chính Cá nhân (CFA)",
                    Organization = "Học viện Quản trị Tài chính Việt",
                    YearsOfExperience = 9,
                    Specialty = "Quản lý dòng tiền cá nhân, Quỹ dự phòng, Thuế TNCN cho Freelancer",
                    Bio = "Chứng chỉ CFA, chuyên đào tạo tư duy tài chính cá nhân cho sinh viên và chuyên gia công nghệ tự do.",
                    ConsultationFee = 250000,
                    IsApproved = true,
                    IsAvailable = true
                },
                new()
                {
                    UserId = expertPendingUser.Id,
                    CategoryId = catIt.Id,
                    Title = "Kỹ sư An toàn Thông tin",
                    Organization = "Trung tâm An ninh mạng Việt",
                    YearsOfExperience = 4,
                    Specialty = "Kiểm thử bảo mật Web, OWASP Top 10, CSRF & XSS",
                    Bio = "Hồ sơ đăng ký làm chuyên gia tư vấn bảo mật ứng dụng web đang chờ quản trị viên phê duyệt.",
                    ConsultationFee = 100000,
                    IsApproved = false,
                    IsAvailable = false
                }
            };

            context.ExpertProfiles.AddRange(experts);
            await context.SaveChangesAsync();
        }

        var expIt = await context.ExpertProfiles.FirstAsync(e => e.UserId == expertItUser.Id);
        var expCareer = await context.ExpertProfiles.FirstAsync(e => e.UserId == expertCareerUser.Id);
        var expPsych = await context.ExpertProfiles.FirstAsync(e => e.UserId == expertPsychUser.Id);
        var expLegal = await context.ExpertProfiles.FirstAsync(e => e.UserId == expertLegalUser.Id);
        var expFinance = await context.ExpertProfiles.FirstAsync(e => e.UserId == expertFinanceUser.Id);

        // 5. Seed Community Questions & Answers
        if (!await context.CommunityQuestions.AnyAsync())
        {
            var now = DateTime.UtcNow;
            var q1 = new CommunityQuestion
            {
                AuthorId = user1.Id,
                CategoryId = catIt.Id,
                Title = "Khi nào nên dùng IMemoryCache và khi nào nên chuyển sang IDistributedCache trong ASP.NET Core MVC?",
                Content = "Nhóm em đang làm bài tập lớn ASP.NET Core MVC và cần tối ưu trang thống kê lẫn danh mục. Xin hỏi thầy/chuyên gia nên phân biệt cách chọn IMemoryCache so với IDistributedCache (Redis/SQL) và ResponseCache như thế nào cho hợp lý?",
                Tags = "asp.net-core,caching,hieu-nang",
                ViewCount = 148,
                Status = QuestionStatus.Resolved,
                IsPinned = true,
                CreatedAt = now.AddDays(-12),
                UpdatedAt = now.AddDays(-11)
            };

            var q2 = new CommunityQuestion
            {
                AuthorId = user2.Id,
                CategoryId = catIt.Id,
                Title = "Cách phòng chống CSRF và XSS khi gửi dữ liệu bằng Fetch API (AJAX) trong Razor View?",
                Content = "Khi em gọi Fetch API POST lên Controller để gửi tin nhắn không cần reload trang, làm sao truyền AntiForgeryToken đúng chuẩn mà không bị lỗi 400 Bad Request ạ?",
                Tags = "ajax,bao-mat,csrf,xss",
                ViewCount = 112,
                Status = QuestionStatus.Resolved,
                IsPinned = true,
                CreatedAt = now.AddDays(-9),
                UpdatedAt = now.AddDays(-8)
            };

            var q3 = new CommunityQuestion
            {
                AuthorId = user1.Id,
                CategoryId = catCareer.Id,
                Title = "Sinh viên năm 3 nên đưa những dự án nào vào CV để ứng tuyển thực tập .NET?",
                Content = "Hiện tại em đã làm một bài tập lớn ASP.NET Core MVC có Identity, EF Core và AJAX. Em nên trình bày phần này trong CV như thế nào để nhà tuyển dụng chú ý?",
                Tags = "cv,thuc-tap,dotnet",
                ViewCount = 95,
                Status = QuestionStatus.Approved,
                IsPinned = false,
                CreatedAt = now.AddDays(-7),
                UpdatedAt = now.AddDays(-7)
            };

            var q4 = new CommunityQuestion
            {
                AuthorId = user2.Id,
                CategoryId = catPsych.Id,
                Title = "Làm sao vượt qua cảm giác quá tải khi vừa đi thực tập vừa làm đồ án cuối kỳ?",
                Content = "Hai tuần nay em thường xuyên mất ngủ vì deadline đồ án trùng lịch công việc ở công ty thực tập. Em nên sắp xếp lại thời gian và tâm lý như thế nào?",
                Tags = "tam-ly,quan-ly-thoi-gian,sinh-vien",
                ViewCount = 74,
                Status = QuestionStatus.Approved,
                IsPinned = false,
                CreatedAt = now.AddDays(-5),
                UpdatedAt = now.AddDays(-5)
            };

            var q5 = new CommunityQuestion
            {
                AuthorId = user3.Id,
                CategoryId = catLegal.Id,
                Title = "Đăng ký bản quyền mã nguồn phần mềm cho nhóm sinh viên khởi nghiệp cần thủ tục gì?",
                Content = "Nhóm em phát triển một nền tảng web tư vấn và muốn bảo hộ quyền tác giả trước khi thương mại hóa. Chi phí và hồ sơ gồm những gì?",
                Tags = "ban-quyen,startup,phap-ly",
                ViewCount = 63,
                Status = QuestionStatus.Approved,
                IsPinned = false,
                CreatedAt = now.AddDays(-4),
                UpdatedAt = now.AddDays(-4)
            };

            var q6 = new CommunityQuestion
            {
                AuthorId = user3.Id,
                CategoryId = catFinance.Id,
                Title = "Lập trình viên nhận dự án freelance cần kê khai thuế TNCN theo mức nào?",
                Content = "Ngoài lương chính ở công ty, em có nhận thêm 2 dự án thiết kế web cho khách hàng doanh nghiệp. Vậy phần thu nhập vãng lai này bị khấu trừ bao nhiêu phần trăm?",
                Tags = "thue-tncn,freelance,tai-chinh",
                ViewCount = 81,
                Status = QuestionStatus.Approved,
                IsPinned = false,
                CreatedAt = now.AddDays(-3),
                UpdatedAt = now.AddDays(-3)
            };

            var q7 = new CommunityQuestion
            {
                AuthorId = user1.Id,
                CategoryId = catCareer.Id,
                Title = "Nên chọn hướng Backend ASP.NET Core hay Fullstack trong năm đầu ra trường?",
                Content = "Em thích làm việc với cơ sở dữ liệu và API nhưng nhiều tin tuyển dụng Junior yêu cầu biết thêm React/Angular. Em nên tập trung sâu một mảng hay học rộng trước?",
                Tags = "huong-nghiep,backend,fullstack",
                ViewCount = 52,
                Status = QuestionStatus.Approved,
                IsPinned = false,
                CreatedAt = now.AddDays(-2),
                UpdatedAt = now.AddDays(-2)
            };

            var q8 = new CommunityQuestion
            {
                AuthorId = user2.Id,
                CategoryId = catIt.Id,
                Title = "Câu hỏi đang chờ duyệt: So sánh EF Core Lazy Loading và Eager Loading (Include)?",
                Content = "Trong bài toán hiển thị danh sách phiên tư vấn kèm tên chuyên gia và danh mục, nên dùng Include() hay Projection Select() để tránh lỗi N+1 query?",
                Tags = "ef-core,linq,performance",
                ViewCount = 12,
                Status = QuestionStatus.Pending,
                IsPinned = false,
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1)
            };

            context.CommunityQuestions.AddRange(q1, q2, q3, q4, q5, q6, q7, q8);
            await context.SaveChangesAsync();

            var answers = new List<CommunityAnswer>
            {
                new()
                {
                    QuestionId = q1.Id,
                    AuthorId = expertItUser.Id,
                    Content = "Bạn nên áp dụng theo 3 lớp:\n1. IMemoryCache cho dữ liệu ít thay đổi trên 1 server (như danh mục tư vấn, top chuyên gia).\n2. IDistributedCache (Redis/SQL Server) khi cần chia sẻ cache giữa nhiều server hoặc lưu dữ liệu dashboard có tính nhất quán cao.\n3. [ResponseCache] cho các endpoint công khai ít phụ thuộc phiên đăng nhập như trang giới thiệu hoặc JSON thống kê công khai.",
                    IsExpertAnswer = true,
                    IsAccepted = true,
                    Upvotes = 18,
                    CreatedAt = now.AddDays(-11)
                },
                new()
                {
                    QuestionId = q1.Id,
                    AuthorId = user2.Id,
                    Content = "Lưu ý thêm là nhớ xóa (Invalidate) key cache mỗi khi Admin thêm/sửa/xóa danh mục để dữ liệu hiển thị không bị cũ.",
                    IsExpertAnswer = false,
                    IsAccepted = false,
                    Upvotes = 6,
                    CreatedAt = now.AddDays(-11).AddHours(3)
                },
                new()
                {
                    QuestionId = q2.Id,
                    AuthorId = expertItUser.Id,
                    Content = "Với Fetch API trong ASP.NET Core MVC:\n- Đặt @Html.AntiForgeryToken() trong form hoặc layout để sinh input __RequestVerificationToken.\n- Ở phía JS, đọc giá trị token và gửi qua header 'RequestVerificationToken'.\n- Trên Controller/Toàn cục, dùng [AutoValidateAntiforgeryToken] và luôn render dữ liệu bằng Razor (@item.Content) để tự động HTML-encode chống XSS.",
                    IsExpertAnswer = true,
                    IsAccepted = true,
                    Upvotes = 15,
                    CreatedAt = now.AddDays(-8)
                },
                new()
                {
                    QuestionId = q3.Id,
                    AuthorId = expertCareerUser.Id,
                    Content = "Trong CV, hãy nêu rõ: (1) Bài toán nghiệp vụ, (2) Công nghệ sử dụng (ASP.NET Core MVC, EF Core, Identity RBAC, Caching, AJAX), (3) Con số kết quả cụ thể như độ phủ kiểm thử hoặc mức cải thiện tốc độ nhờ cache, kèm link GitHub sạch sẽ có README hướng dẫn chạy.",
                    IsExpertAnswer = true,
                    IsAccepted = false,
                    Upvotes = 11,
                    CreatedAt = now.AddDays(-6)
                },
                new()
                {
                    QuestionId = q4.Id,
                    AuthorId = expertPsychUser.Id,
                    Content = "Bạn hãy thử chia nhỏ các đầu việc theo quy tắc 3 ưu tiên mỗi ngày, đặt giới hạn giờ nghỉ ngơi cố định trước 23h30 và trao đổi thẳng thắn với mentor thực tập về lịch thi/đồ án để được điều chỉnh khối lượng phù hợp.",
                    IsExpertAnswer = true,
                    IsAccepted = false,
                    Upvotes = 9,
                    CreatedAt = now.AddDays(-4)
                },
                new()
                {
                    QuestionId = q5.Id,
                    AuthorId = expertLegalUser.Id,
                    Content = "Chương trình máy tính được bảo hộ quyền tác giả tại Cục Bản quyền Tác giả. Hồ sơ gồm tờ khai đăng ký, 2 bản sao mã nguồn/giao diện in hoặc đĩa CD, văn bản thỏa thuận đồng tác giả giữa các thành viên nhóm.",
                    IsExpertAnswer = true,
                    IsAccepted = false,
                    Upvotes = 7,
                    CreatedAt = now.AddDays(-3)
                },
                new()
                {
                    QuestionId = q6.Id,
                    AuthorId = expertFinanceUser.Id,
                    Content = "Với hợp đồng dịch vụ cá nhân từ 2 triệu đồng/lần trở lên không ký hợp đồng lao động từ 3 tháng, doanh nghiệp chi trả sẽ tạm khấu trừ 10% thuế TNCN. Cuối năm bạn tổng hợp toàn bộ thu nhập để quyết toán thuế theo biểu lũy tiến.",
                    IsExpertAnswer = true,
                    IsAccepted = false,
                    Upvotes = 10,
                    CreatedAt = now.AddDays(-2)
                }
            };
            context.CommunityAnswers.AddRange(answers);
            await context.SaveChangesAsync();
        }

        // 6. Seed Consultation Sessions, Messages & Reviews
        if (!await context.ConsultationSessions.AnyAsync())
        {
            var now = DateTime.UtcNow;

            var s1 = new ConsultationSession
            {
                Code = "TV-2026-0001",
                UserId = user1.Id,
                ExpertProfileId = expIt.Id,
                CategoryId = catIt.Id,
                Subject = "Tối ưu kiến trúc EF Core & Caching cho đồ án ASP.NET Core MVC",
                Description = "Em muốn nhờ thầy review sơ đồ quan hệ 8 bảng và cách kết hợp IMemoryCache với IDistributedCache trong project của nhóm.",
                ScheduledAt = now.AddDays(-10),
                Status = ConsultationStatus.Completed,
                IsUrgent = false,
                CreatedAt = now.AddDays(-12),
                UpdatedAt = now.AddDays(-10)
            };

            var s2 = new ConsultationSession
            {
                Code = "TV-2026-0002",
                UserId = user2.Id,
                ExpertProfileId = expCareer.Id,
                CategoryId = catCareer.Id,
                Subject = "Review CV ứng tuyển vị trí .NET Intern / Junior",
                Description = "Em đã có 2 dự án học tập bằng C# và SQL Server, mong cô góp ý cách viết phần kinh nghiệm dự án và chuẩn bị câu hỏi phỏng vấn.",
                ScheduledAt = now.AddDays(-6),
                Status = ConsultationStatus.Completed,
                IsUrgent = false,
                CreatedAt = now.AddDays(-8),
                UpdatedAt = now.AddDays(-6)
            };

            var s3 = new ConsultationSession
            {
                Code = "TV-2026-0003",
                UserId = user1.Id,
                ExpertProfileId = expPsych.Id,
                CategoryId = catPsych.Id,
                Subject = "Quản lý căng thẳng trước kỳ bảo vệ đồ án tốt nghiệp",
                Description = "Em hay bị hồi hộp khi thuyết trình trước hội đồng và khó tập trung vào buổi tối.",
                ScheduledAt = now.AddDays(1),
                Status = ConsultationStatus.InProgress,
                IsUrgent = true,
                CreatedAt = now.AddDays(-2),
                UpdatedAt = now.AddHours(-3)
            };

            var s4 = new ConsultationSession
            {
                Code = "TV-2026-0004",
                UserId = user3.Id,
                ExpertProfileId = expLegal.Id,
                CategoryId = catLegal.Id,
                Subject = "Tư vấn soạn thỏa thuận cổ đông sáng lập (Founders Agreement)",
                Description = "Nhóm 3 thành viên chuẩn bị góp vốn thành lập công ty phần mềm, cần tư vấn điều khoản vesting và quyền sở hữu mã nguồn.",
                ScheduledAt = now.AddDays(2),
                Status = ConsultationStatus.Pending,
                IsUrgent = true,
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1)
            };

            var s5 = new ConsultationSession
            {
                Code = "TV-2026-0005",
                UserId = user2.Id,
                ExpertProfileId = expFinance.Id,
                CategoryId = catFinance.Id,
                Subject = "Xây dựng quỹ dự phòng khẩn cấp cho người mới đi làm",
                Description = "Với mức thu nhập khởi điểm 12 triệu/tháng ở Hà Nội, em nên phân bổ tỷ lệ tiết kiệm và đầu tư như thế nào?",
                ScheduledAt = now.AddDays(3),
                Status = ConsultationStatus.Pending,
                IsUrgent = false,
                CreatedAt = now.AddHours(-16),
                UpdatedAt = now.AddHours(-16)
            };

            var s6 = new ConsultationSession
            {
                Code = "TV-2026-0006",
                UserId = user3.Id,
                ExpertProfileId = expIt.Id,
                CategoryId = catIt.Id,
                Subject = "Kiểm tra khả năng mở rộng cơ sở dữ liệu SQLite sang SQL Server",
                Description = "Phiên tư vấn đã tạm hoãn do thay đổi kế hoạch triển khai hạ tầng.",
                ScheduledAt = now.AddDays(-14),
                Status = ConsultationStatus.Cancelled,
                IsUrgent = false,
                CreatedAt = now.AddDays(-16),
                UpdatedAt = now.AddDays(-15)
            };

            context.ConsultationSessions.AddRange(s1, s2, s3, s4, s5, s6);
            await context.SaveChangesAsync();

            var messages = new List<ConsultationMessage>
            {
                new()
                {
                    SessionId = s1.Id,
                    SenderId = user1.Id,
                    Content = "Em chào thầy ạ! Em gửi thầy mô hình 8 bảng của nhóm và phần cấu hình DeleteBehavior.Restrict để tránh vòng lặp cascade.",
                    SentAt = now.AddDays(-11),
                    IsRead = true
                },
                new()
                {
                    SessionId = s1.Id,
                    SenderId = expertItUser.Id,
                    Content = "Chào em, cấu trúc tách bảng User - ExpertProfile - ConsultationSession rất rõ ràng. Em nhớ thêm chỉ mục (Index) cho cột Slug, Code và thiết lập Cache Invalidation khi CRUD nhé.",
                    SentAt = now.AddDays(-10).AddHours(-2),
                    IsRead = true
                },
                new()
                {
                    SessionId = s1.Id,
                    SenderId = user1.Id,
                    Content = "Dạ em đã bổ sung CacheService và kiểm thử đạt tốc độ phản hồi nhanh hơn rõ rệt. Em cảm ơn thầy nhiều ạ!",
                    SentAt = now.AddDays(-10),
                    IsRead = true
                },
                new()
                {
                    SessionId = s2.Id,
                    SenderId = user2.Id,
                    Content = "Em chào cô Hà, em muốn hỏi cách nhấn mạnh phần AJAX và Identity RBAC trong CV ạ.",
                    SentAt = now.AddDays(-7),
                    IsRead = true
                },
                new()
                {
                    SessionId = s2.Id,
                    SenderId = expertCareerUser.Id,
                    Content = "Cô đã xem CV của Kiệt. Em hãy đưa phần kết quả triển khai kỹ thuật lên đầu mục Dự án và đính kèm ảnh chụp giao diện hoặc demo link để nhà tuyển dụng dễ đánh giá.",
                    SentAt = now.AddDays(-6),
                    IsRead = true
                },
                new()
                {
                    SessionId = s3.Id,
                    SenderId = user1.Id,
                    Content = "Cô ơi, còn 5 ngày nữa là bảo vệ rồi nhưng em vẫn lo mình sẽ quên ý khi thầy cô hỏi phản biện.",
                    SentAt = now.AddDays(-1),
                    IsRead = true
                },
                new()
                {
                    SessionId = s3.Id,
                    SenderId = expertPsychUser.Id,
                    Content = "Chào Linh, mình đã tiếp nhận phiên tư vấn. Hôm nay bạn hãy thử tập trình bày 7 phút trước gương và ghi ra 5 câu hỏi phản biện phổ biến nhất nhé, tối nay cô sẽ trao đổi tiếp cùng bạn.",
                    SentAt = now.AddHours(-3),
                    IsRead = false
                }
            };
            context.ConsultationMessages.AddRange(messages);
            await context.SaveChangesAsync();

            var reviews = new List<ExpertReview>
            {
                new()
                {
                    SessionId = s1.Id,
                    UserId = user1.Id,
                    ExpertProfileId = expIt.Id,
                    Rating = 5,
                    Comment = "Thầy hướng dẫn cực kỳ chi tiết, chỉ đúng chỗ cần tối ưu truy vấn EF Core và bảo mật Anti-CSRF.",
                    CreatedAt = now.AddDays(-9)
                },
                new()
                {
                    SessionId = s2.Id,
                    UserId = user2.Id,
                    ExpertProfileId = expCareer.Id,
                    Rating = 5,
                    Comment = "Cô góp ý CV rất thực tế, sát tiêu chí tuyển dụng doanh nghiệp CNTT.",
                    CreatedAt = now.AddDays(-5)
                }
            };
            context.ExpertReviews.AddRange(reviews);
            await context.SaveChangesAsync();

            // Recalculate expert rating stats
            expIt.RatingAverage = 5.0;
            expIt.TotalReviews = 1;
            expCareer.RatingAverage = 5.0;
            expCareer.TotalReviews = 1;
            await context.SaveChangesAsync();
        }

        // 7. Idempotent Demo Waiting & Multi-Room Inbox Seed (TV-2026-0007 & TV-2026-0008 for expert.it)
        var nowUtc = DateTime.UtcNow;
        if (!await context.ConsultationSessions.AnyAsync(s => s.Code == "TV-2026-0007"))
        {
            var s7 = new ConsultationSession
            {
                Code = "TV-2026-0007",
                UserId = user2.Id,
                ExpertProfileId = expIt.Id,
                CategoryId = catIt.Id,
                Subject = "Tối ưu EF Core & SQLite WAL cho tính năng SignalR",
                Description = "Nhóm em muốn hỏi cách cấu hình PRAGMA busy_timeout=5000 và Cursor Pagination khi nhiều sinh viên chat cùng lúc.",
                ScheduledAt = nowUtc.AddHours(4),
                Status = ConsultationStatus.Pending,
                IsUrgent = true,
                CreatedAt = nowUtc.AddHours(-2),
                UpdatedAt = nowUtc.AddMinutes(-18)
            };
            context.ConsultationSessions.Add(s7);
            await context.SaveChangesAsync();

            context.ConsultationMessages.AddRange(
                new ConsultationMessage
                {
                    SessionId = s7.Id,
                    SenderId = user2.Id,
                    Content = "Em chào thầy Hùng! Em vừa gửi yêu cầu tư vấn cấu hình SQLite WAL + SignalR cho đồ án môn học ạ.",
                    SentAt = nowUtc.AddMinutes(-25),
                    IsRead = false,
                    ClientMessageId = Guid.NewGuid().ToString("N")
                },
                new ConsultationMessage
                {
                    SessionId = s7.Id,
                    SenderId = user2.Id,
                    Content = "Thầy xem giúp em thêm phần chống gửi trùng tin nhắn ClientMessageId khi mạng chập chờn với ạ!",
                    SentAt = nowUtc.AddMinutes(-18),
                    IsRead = false,
                    ClientMessageId = Guid.NewGuid().ToString("N")
                });
            await context.SaveChangesAsync();
        }

        if (!await context.ConsultationSessions.AnyAsync(s => s.Code == "TV-2026-0008"))
        {
            var s8 = new ConsultationSession
            {
                Code = "TV-2026-0008",
                UserId = user1.Id,
                ExpertProfileId = expIt.Id,
                CategoryId = catIt.Id,
                Subject = "Review kiến trúc Caching L1/L2 & ASP.NET Core Security Headers",
                Description = "Nhờ chuyên gia góp ý cấu trúc CacheService trước buổi bảo vệ chính thức.",
                ScheduledAt = nowUtc.AddDays(1),
                Status = ConsultationStatus.InProgress,
                IsUrgent = false,
                CreatedAt = nowUtc.AddDays(-1),
                UpdatedAt = nowUtc.AddMinutes(-9)
            };
            context.ConsultationSessions.Add(s8);
            await context.SaveChangesAsync();

            context.ConsultationMessages.AddRange(
                new ConsultationMessage
                {
                    SessionId = s8.Id,
                    SenderId = expertItUser.Id,
                    Content = "Chào Linh, thầy đã mở phòng review Caching L1/L2 cho em. Em gửi cấu hình CacheService lên nhé.",
                    SentAt = nowUtc.AddHours(-3),
                    IsRead = true,
                    ReadAt = nowUtc.AddHours(-2),
                    ClientMessageId = Guid.NewGuid().ToString("N")
                },
                new ConsultationMessage
                {
                    SessionId = s8.Id,
                    SenderId = user1.Id,
                    Content = "Dạ em gửi kết quả đo CACHE HIT (0.003 ms) rồi ạ, thầy kiểm tra giúp em xem đã ổn chưa ạ?",
                    SentAt = nowUtc.AddMinutes(-9),
                    IsRead = false,
                    ClientMessageId = Guid.NewGuid().ToString("N")
                });
            await context.SaveChangesAsync();
        }

        // Ensure existing Pending seed rooms TV-2026-0004 and TV-2026-0005 also show unread preview messages
        foreach (var pendingCode in new[] { "TV-2026-0004", "TV-2026-0005" })
        {
            var pendingSession = await context.ConsultationSessions
                .Include(s => s.Messages)
                .FirstOrDefaultAsync(s => s.Code == pendingCode);
            if (pendingSession != null && !pendingSession.Messages.Any())
            {
                context.ConsultationMessages.Add(new ConsultationMessage
                {
                    SessionId = pendingSession.Id,
                    SenderId = pendingSession.UserId,
                    Content = pendingSession.Description,
                    SentAt = pendingSession.CreatedAt,
                    IsRead = false,
                    ClientMessageId = Guid.NewGuid().ToString("N")
                });
                await context.SaveChangesAsync();
            }
        }
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string password,
        string fullName,
        string bio,
        string role)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user == null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName,
                Bio = bio,
                IsActive = true
            };
            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"Cannot seed user {email}: {string.Join(", ", result.Errors.Select(e => e.Description))}");
            }
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            await userManager.AddToRoleAsync(user, role);
        }

        return user;
    }
}
