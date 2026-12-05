# ConsultHub — Ứng dụng Tư vấn Chuyên môn Trực tuyến (Đề tài 24)

Bài tập lớn học phần **Lập trình Web Nâng cao** — Khoa Công nghệ Thông tin, Trường Đại học Mở Hà Nội.

## 1. Công nghệ sử dụng
- **Nền tảng:** .NET 10 (LTS) — ASP.NET Core MVC
- **Cơ sở dữ liệu:** Entity Framework Core + SQLite (`Data/consulthub.db`), tự động migrate & seed dữ liệu mẫu khi khởi chạy
- **Xác thực & Phân quyền:** ASP.NET Core Identity với 3 vai trò (`Admin`, `Expert`, `User`)
- **Giao diện & Tương tác:** Razor View, Bootstrap 5, Bootstrap Icons, Chart.js, Fetch API (AJAX + Partial View)
- **Caching:** `IMemoryCache` (L1), `IDistributedCache` (L2), và `[ResponseCache]`
- **Bảo mật:** `AutoValidateAntiforgeryTokenAttribute` (CSRF), Razor HTML encoding + `SecurityHeadersMiddleware` (XSS/Clickjacking), `HttpOnly` Cookie & Session, kiểm tra quyền sở hữu tài nguyên (IDOR)
- **Kiểm thử:** xUnit + `Microsoft.AspNetCore.Mvc.Testing` (`tests/ConsultHub.Tests`)

## 2. Cấu trúc thư mục
```text
Uni-IT38/
├── ConsultHub.sln
├── README.md
├── src/ConsultHub/
│   ├── Controllers/          # 7 Controllers (Home, Account, Categories, Experts, Consultations, Community, Admin)
│   ├── Data/                 # ApplicationDbContext, DbInitializer, Migrations
│   ├── Middleware/           # SecurityHeadersMiddleware
│   ├── Models/               # Entities & ViewModels
│   ├── Services/             # CacheService, StatisticsService, NotificationService
│   ├── Views/                # Razor Views & Partials
│   └── wwwroot/              # CSS, JS (AJAX Fetch API), Bootstrap/jQuery
└── tests/ConsultHub.Tests/   # 13 Unit & Integration Tests
```

## 3. Tài khoản Demo được Seed sẵn

| Vai trò | Email | Mật khẩu | Ghi chú |
|---|---|---|---|
| **Admin** | `admin@consulthub.vn` | `Admin@123` | Quản trị toàn hệ thống, Dashboard & Cache, Kiểm duyệt |
| **Expert (CNTT)** | `expert.it@consulthub.vn` | `Expert@123` | TS. Trần Hoàng Nam — Tư vấn 1-1 & trả lời cộng đồng |
| **Expert (Hướng nghiệp)** | `expert.career@consulthub.vn` | `Expert@123` | ThS. Lê Thu Hà |
| **Expert (Tâm lý)** | `expert.psych@consulthub.vn` | `Expert@123` | ThS. Phạm Ngọc Anh |
| **Expert (Pháp lý)** | `expert.legal@consulthub.vn` | `Expert@123` | Luật sư Đỗ Quốc Bảo |
| **Expert (Tài chính)** | `expert.finance@consulthub.vn` | `Expert@123` | CFA Vũ Thanh Tùng |
| **Chuyên gia chờ duyệt** | `expert.pending@consulthub.vn` | `Expert@123` | Demo chức năng phê duyệt chuyên gia của Admin |
| **User** | `user1@consulthub.vn` | `User@123` | Nguyễn Thị Mai Linh (ngoài ra còn `user2`, `user3`) |

> Trang Đăng nhập (`/Account/Login`) có sẵn nút điền nhanh tài khoản Admin / Expert / User để thuận tiện demo.

## 4. Hướng dẫn Cài đặt & Chạy ứng dụng

### Yêu cầu môi trường
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (hoặc mở `ConsultHub.sln` bằng Visual Studio 2022/2026)

### Chạy bằng dòng lệnh (CLI)
```bash
# 1. Khôi phục gói & biên dịch
dotnet restore ConsultHub.sln
dotnet build ConsultHub.sln

# 2. Chạy kiểm thử tự động (xUnit)
dotnet test ConsultHub.sln

# 3. Khởi chạy ứng dụng web (tự động chạy Migrate + Seed SQLite)
dotnet run --project src/ConsultHub/ConsultHub.csproj
```
Mở trình duyệt truy cập URL hiển thị trên terminal (mặc định `http://localhost:5000` hoặc `https://localhost:5001`, hoặc chỉ định `--urls http://localhost:5055`).

### Quản lý EF Core Migration (Local Tool)
```bash
dotnet tool restore
dotnet tool run dotnet-ef migrations add <TenMigration> --project src/ConsultHub --output-dir Data/Migrations
dotnet tool run dotnet-ef database update --project src/ConsultHub
```
