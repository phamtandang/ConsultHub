# ConsultHub — Ứng dụng Tư vấn Chuyên môn Trực tuyến (Đề tài 24)

Bài tập lớn học phần **Lập trình Web Nâng cao** — Khoa Công nghệ Thông tin, Trường Đại học Mở Hà Nội.

## 1. Công nghệ sử dụng
- **Nền tảng:** .NET 10 (LTS) — ASP.NET Core MVC & SignalR (`/hubs/consultation`)
- **Cơ sở dữ liệu (Dual-Provider):** Entity Framework Core + **SQLite WAL** (mặc định khi chạy local không cần Docker) hoặc **PostgreSQL 16** (khi chạy Container / Production)
- **Giao tiếp thời gian thực & Hàng đợi:** ASP.NET Core **SignalR** (chat 1-1 delta, Optimistic UI, Presence, Typing, Read Receipt `✓✓`, chuông thông báo đa phòng) kết hợp **RabbitMQ 4** (Topic Exchange + Dead-Letter Queue `DLQ`, tự động fallback sang `ChannelNotificationQueue` khi không chạy Docker)
- **Không gian làm việc Tư vấn viên (`/Consultations/Dashboard`):** 3 KPI năng suất thực tế từ DB (Hôm nay còn lại, Tuần vừa rồi đã tư vấn, Tổng năng suất tích lũy) và Lịch tuần kiểu Outlook 7 ngày (T2–CN) tự động đồng bộ real-time qua SignalR khi khách hàng đặt lịch mới
- **Caching & Scale-out:** `IMemoryCache` (L1), **Redis 7** / `IDistributedCache` (L2 + **SignalR Redis Backplane**), và `[ResponseCache]`
- **Xác thực & Bảo mật:** ASP.NET Core Identity (`Admin`, `Expert`, `User`), `AutoValidateAntiforgeryTokenAttribute` (CSRF), Razor HTML encoding + `SecurityHeadersMiddleware`, Anti-IDOR, Rate Limiter
- **Kiểm thử:** xUnit + `Microsoft.AspNetCore.Mvc.Testing` (`tests/ConsultHub.Tests` — 30 tests)

## 2. Cấu trúc thư mục
```text
Uni-IT38/
├── ConsultHub.sln
├── Dockerfile
├── docker-compose.yml
├── README.md
├── src/ConsultHub/
│   ├── Controllers/          # 7 Controllers (Home, Account, Categories, Experts, Consultations, Community, Admin)
│   ├── Data/                 # ApplicationDbContext, SqlitePragmaConnectionInterceptor, DbInitializer, Migrations
│   ├── Hubs/                 # ConsultationHub (SignalR WebSockets)
│   ├── Middleware/           # SecurityHeadersMiddleware
│   ├── Models/               # Entities & ViewModels
│   ├── Services/             # CacheService, StatisticsService, ConsultationChatService, ChatPresenceTracker, HybridNotificationQueue, NotificationDispatcherWorker
│   ├── Views/                # Razor Views & Partials
│   └── wwwroot/              # CSS, JS (SignalR Client + Fetch API), Bootstrap/jQuery
└── tests/ConsultHub.Tests/   # 30 Unit, Integration, SignalR & Queue Tests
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
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (cho chế độ Local SQLite + In-Memory fallback)
- [Docker Desktop / Docker Compose](https://www.docker.com/) (tùy chọn cho chế độ Full Production Stack: PostgreSQL + Redis + RabbitMQ)

### Chế độ 1: Chạy nhanh Local (Không cần Docker — SQLite WAL + In-Memory Channel)
```bash
# 1. Khôi phục gói & biên dịch
dotnet restore ConsultHub.sln
dotnet build ConsultHub.sln

# 2. Chạy kiểm thử tự động (30 tests)
dotnet test ConsultHub.sln

# 3. Khởi chạy ứng dụng web (tự động Migrate + SQLite WAL + Seed)
dotnet run --project src/ConsultHub/ConsultHub.csproj
```
Mở trình duyệt truy cập URL hiển thị trên terminal (mặc định `http://localhost:5000` hoặc chỉ định `--urls http://localhost:5055`).

### Chế độ 2: Chạy Full Production Stack với Docker Compose (PostgreSQL 16 + Redis 7 + RabbitMQ 4)
```bash
# Khởi chạy trọn bộ web + postgres + redis + rabbitmq
docker compose up -d --build
```
- **Ứng dụng Web:** `http://localhost:8080`
- **Healthcheck hạ tầng:** `http://localhost:8080/health`
- **RabbitMQ Management UI:** `http://localhost:15672` (user: `consulthub` / pass: `consulthub_dev_password`)

*(Hoặc chỉ bật hạ tầng `docker compose up -d postgres redis rabbitmq` rồi chạy `dotnet run` với biến môi trường `Database__Provider=Postgres`, `Caching__Provider=Redis`, `Messaging__Provider=RabbitMQ`.)*

### Quản lý EF Core Migration (Local Tool)
```bash
dotnet tool restore
dotnet tool run dotnet-ef migrations add <TenMigration> --project src/ConsultHub --output-dir Data/Migrations
dotnet tool run dotnet-ef database update --project src/ConsultHub
```
