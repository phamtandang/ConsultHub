# ConsultHub — Ứng dụng Tư vấn Chuyên môn Trực tuyến (Đề tài 24)

Bài tập lớn học phần **Lập trình Web Nâng cao** — Khoa Công nghệ Thông tin, Trường Đại học Mở Hà Nội.

- **Lớp học phần:** Lớp CDNVT621 - IT38
- **Sinh viên thực hiện:** Phạm Tấn Dăng — MSSV: 24C1002H3252

## 1. Công nghệ & Kiến trúc hệ thống
- **Nền tảng Production Container Stack:** `.NET 10 (LTS)` — ASP.NET Core MVC & SignalR (`/hubs/consultation`) đóng gói đa tầng cùng `Docker Compose` (`postgres` + `redis` + `rabbitmq` + `web`, giám sát qua `GET /health`).
- **Cơ sở dữ liệu (Dual-Provider):** Entity Framework Core + **PostgreSQL 16** (`Npgsql` chuẩn hóa UTC `timestamp with time zone` trong Docker Compose); hỗ trợ fallback sang **SQLite WAL** cho kiểm thử tự động độc lập (`30/30` tests) và chạy phát triển CLI không cần Docker.
- **Giao tiếp thời gian thực & Hàng đợi thông báo:** ASP.NET Core **SignalR** (chat 1-1 delta, Optimistic UI, Presence, Typing, Read Receipt `✓✓`, Cursor Pagination, fallback HTTP POST AJAX) kết hợp **RabbitMQ 4** (Topic Exchange `consulthub.notifications` + Dead-Letter Queue `DLQ`, tự động fallback sang `ChannelNotificationQueue` khi chạy local không Docker).
- **Dashboard Tư vấn viên & Lịch tuần kiểu Outlook (`/Consultations/Dashboard`):** Hiển thị 2 vùng dữ liệu thật từ CSDL — 3 KPI năng suất (*Hôm nay còn lại*, *Tuần vừa rồi đã tư vấn*, *Tổng năng suất tích lũy*) và *Lịch tuần 7 ngày (T2–CN)* tự động đồng bộ real-time qua SignalR khi người dùng đặt lịch mới.
- **Hộp thư Đa phòng & Chuông/Toast thông báo (`/Consultations`):** Lọc nhanh 5 trạng thái phòng, thanh chuyển phòng nhanh khi đang tư vấn, Chuông (`/Consultations/UnreadSummary`) và Toast góc phải dưới qua nhóm cá nhân `user:{userId}`.
- **Caching & Scale-out:** `IMemoryCache` (L1), **Redis 7** cho `IDistributedCache` (L2 + **SignalR Redis Backplane**), và `[ResponseCache]`.
- **Xác thực & Bảo mật OWASP:** ASP.NET Core Identity (`Admin`, `Expert`, `User`), `AutoValidateAntiforgeryTokenAttribute` (CSRF), Razor HTML encoding + `SecurityHeadersMiddleware`, Anti-IDOR (`CanAccessSession`), và Rate Limiter.
- **Kiểm thử tự động:** xUnit + `Microsoft.AspNetCore.Mvc.Testing` (`tests/ConsultHub.Tests` — `30/30` tests).

## 2. Các phân hệ & Endpoint trọng yếu

| Phân hệ | Route / Endpoint chính | Chức năng nổi bật |
|---|---|---|
| **Trang chủ & Thống kê công khai** | `/`, `/Home/About`, `/Home/PublicStats` | Trang giới thiệu, thống kê công khai (`IMemoryCache` & `[ResponseCache]`) |
| **Chuyên gia & Phê duyệt** | `/Experts`, `/Experts/Filter`, `/Experts/Details/{id}`, `/Experts/Apply` | Tìm & lọc AJAX Partial View (debounce 350ms), ứng tuyển và duyệt chuyên gia |
| **Đặt lịch Tư vấn 1-1** | `/Consultations/Create` | Đặt lịch `TV-YYYY-XXXX`, đẩy `ConsultationBookedJob` qua RabbitMQ & SignalR |
| **Dashboard Tư vấn viên** | `/Consultations/Dashboard`, `/Consultations/DashboardData` | 3 KPI năng suất từ DB & Lịch tuần kiểu Outlook (T2–CN) đồng bộ real-time |
| **Hộp thư Đa phòng & Chat 1-1** | `/Consultations`, `/Consultations/Details/{id}`, `/hubs/consultation` | Chat 1-1 SignalR + Redis Backplane, Room Switcher, Chuông `/UnreadSummary` & Toast |
| **Diễn đàn Cộng đồng Hỏi-Đáp** | `/Community`, `/Community/Filter`, `/Community/Details/{id}` | Đăng câu hỏi, trả lời AJAX gắn huy hiệu Chuyên gia, Upvote & Chọn giải pháp |
| **Quản trị & Kiểm duyệt** | `/Admin/Dashboard`, `/Admin/Moderation`, `/Admin/Users` | Biểu đồ Chart.js, đo Cache MISS/HIT (`ElapsedMs`), kiểm duyệt AJAX, RBAC & xuất CSV |
| **Hạ tầng & Healthcheck** | `GET /health`, RabbitMQ UI `:15672` | Kiểm tra tình trạng DB, Redis, RabbitMQ & quản lý Exchange / Queue / DLQ |

## 3. Cấu trúc thư mục
```text
Uni-IT38/
├── ConsultHub.sln
├── .dockerignore
├── Dockerfile
├── docker-compose.yml
├── README.md
├── src/ConsultHub/
│   ├── Controllers/          # 7 Controllers (Home, Account, Categories, Experts, Consultations, Community, Admin)
│   ├── Data/                 # ApplicationDbContext, SqlitePragmaConnectionInterceptor, DbInitializer, Migrations
│   ├── Hubs/                 # ConsultationHub (SignalR WebSockets)
│   ├── Middleware/           # SecurityHeadersMiddleware
│   ├── Models/               # Entities & ViewModels
│   ├── Services/             # CacheService, StatisticsService, ConsultationChatService, ChatPresenceTracker,
│   │                         # MessagingOptions, NotificationQueue, NotificationDispatcherWorker, NotificationService
│   ├── Views/                # Razor Views & Partials (kèm Consultations/Dashboard.cshtml)
│   └── wwwroot/              # CSS, JS (SignalR Client + Fetch API), Bootstrap/jQuery
└── tests/ConsultHub.Tests/   # CacheServiceTests, WebIntegrationTests, SignalRRealtimeChatTests (30 tests)
```

## 4. Tài khoản Demo được Seed sẵn

| Vai trò | Email | Mật khẩu | Ghi chú |
|---|---|---|---|
| **Admin** | `admin@consulthub.vn` | `Admin@123` | Quản trị toàn hệ thống, Dashboard & Cache, Kiểm duyệt, RBAC |
| **Expert (CNTT)** | `expert.it@consulthub.vn` | `Expert@123` | TS. Trần Hoàng Nam — Dashboard Tư vấn viên & Lịch tuần Outlook (`/Consultations/Dashboard`), Hộp thư đa phòng (`/Consultations`), tư vấn 1-1 & trả lời cộng đồng |
| **Expert (Hướng nghiệp)** | `expert.career@consulthub.vn` | `Expert@123` | ThS. Lê Thu Hà |
| **Expert (Tâm lý)** | `expert.psych@consulthub.vn` | `Expert@123` | ThS. Phạm Ngọc Anh |
| **Expert (Pháp lý)** | `expert.legal@consulthub.vn` | `Expert@123` | Luật sư Đỗ Quốc Bảo |
| **Expert (Tài chính)** | `expert.finance@consulthub.vn` | `Expert@123` | CFA Vũ Thanh Tùng |
| **Chuyên gia chờ duyệt** | `expert.pending@consulthub.vn` | `Expert@123` | Demo chức năng phê duyệt chuyên gia của Admin |
| **User** | `user1@consulthub.vn` | `User@123` | Nguyễn Thị Mai Linh (ngoài ra còn `user2`, `user3`) |

> Trang Đăng nhập (`/Account/Login`) có sẵn nút điền nhanh tài khoản Admin / Expert / User để thuận tiện demo.

## 5. Hướng dẫn Cài đặt & Khởi chạy

### Yêu cầu môi trường
- [Docker Desktop / Docker Compose](https://www.docker.com/) (khuyên dùng cho Full Production Stack: PostgreSQL 16 + Redis 7 + RabbitMQ 4 + Web)
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (để biên dịch, chạy 30 bài kiểm thử xUnit và phát triển qua CLI)

### Cách 1 (Khuyên dùng): Khởi chạy Full Production Stack với Docker Compose
Khởi chạy đồng bộ 4 container `postgres:16-alpine`, `redis:7-alpine`, `rabbitmq:4-management-alpine` và `web`:
```bash
docker compose up -d --build
```
- **Ứng dụng Web:** `http://localhost:8080`
- **Healthcheck hạ tầng:** `http://localhost:8080/health`
- **RabbitMQ Management UI:** `http://localhost:15672` (tài khoản: `consulthub` / mật khẩu: `consulthub_dev_password`)

*(Hoặc chỉ bật hạ tầng `docker compose up -d postgres redis rabbitmq` rồi chạy ứng dụng từ CLI với biến môi trường `Database__Provider=Postgres`, `Caching__Provider=Redis`, `Messaging__Provider=RabbitMQ`.)*

### Cách 2: Biên dịch, Kiểm thử tự động (30 tests) & Chạy phát triển bằng .NET 10 CLI
Khi chưa bật Docker, hệ thống tự động sử dụng **SQLite WAL** và **In-Memory `ChannelNotificationQueue`**:
```bash
# 1. Khôi phục gói & biên dịch
dotnet restore ConsultHub.sln
dotnet build ConsultHub.sln

# 2. Chạy kiểm thử tự động (30/30 tests)
dotnet test ConsultHub.sln

# 3. Khởi chạy ứng dụng web (tự động Migrate + SQLite WAL + Seed)
dotnet run --project src/ConsultHub/ConsultHub.csproj
```
Mở trình duyệt truy cập URL hiển thị trên terminal (mặc định `http://localhost:5000` hoặc chỉ định `--urls http://localhost:5055`).

### Quản lý EF Core Migration (Local Tool)
```bash
dotnet tool restore
dotnet tool run dotnet-ef migrations add <TenMigration> --project src/ConsultHub --output-dir Data/Migrations
dotnet tool run dotnet-ef database update --project src/ConsultHub
```
