using System.Text.Encodings.Web;
using System.Text.Unicode;
using ConsultHub.Data;
using ConsultHub.Hubs;
using ConsultHub.Middleware;
using ConsultHub.Models.Entities;
using ConsultHub.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.WebEncoders;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

var dbProvider = builder.Configuration["Database:Provider"] ?? "Sqlite";
var usePostgres = string.Equals(dbProvider, "Postgres", StringComparison.OrdinalIgnoreCase);

var cacheProvider = builder.Configuration["Caching:Provider"] ?? "Memory";
var redisConfig = builder.Configuration["Caching:Redis:Configuration"] ?? "localhost:6379,abortConnect=false";
var redisInstance = builder.Configuration["Caching:Redis:InstanceName"] ?? "consulthub:";
var useRedis = string.Equals(cacheProvider, "Redis", StringComparison.OrdinalIgnoreCase);

builder.Services.Configure<MessagingOptions>(
    builder.Configuration.GetSection(MessagingOptions.SectionName));
var messagingProvider = builder.Configuration[$"{MessagingOptions.SectionName}:Provider"] ?? "Auto";
var rmqMgmtUrl = builder.Configuration[$"{MessagingOptions.SectionName}:RabbitMQ:ManagementUrl"] ?? "http://localhost:15672";

var infraStatus = new InfrastructureStatus(
    DatabaseProvider: usePostgres ? "PostgreSQL (Npgsql)" : "SQLite (WAL)",
    CacheProvider: useRedis ? "Redis (L2 Distributed)" : "DistributedMemory (L2 In-Process)",
    SignalRBackplane: useRedis ? "Redis Backplane" : "In-Process Hub",
    ConfiguredMessagingProvider: messagingProvider,
    RabbitMqManagementUrl: rmqMgmtUrl);
builder.Services.AddSingleton(infraStatus);

// 1. Database (EF Core: SQLite WAL for local/dev OR PostgreSQL for containers/prod)
builder.Services.AddSingleton<SqlitePragmaConnectionInterceptor>();
builder.Services.AddDbContext<ApplicationDbContext>((sp, options) =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    if (usePostgres)
    {
        var pgConn = config.GetConnectionString("PostgresConnection")
            ?? throw new InvalidOperationException("ConnectionStrings:PostgresConnection is required when Database:Provider=Postgres.");
        options.UseNpgsql(pgConn);
    }
    else
    {
        var sqliteConn = config.GetConnectionString("DefaultConnection")
            ?? "Data Source=Data/consulthub.db";
        options.UseSqlite(sqliteConn)
            .AddInterceptors(sp.GetRequiredService<SqlitePragmaConnectionInterceptor>());
    }
});

// 2. Identity & Role-Based Access Control (RBAC)
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredLength = 6;
    options.User.RequireUniqueEmail = true;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    options.Lockout.MaxFailedAccessAttempts = 5;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// 3. Cookie & Session Security
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

// 4. Caching Layers (IMemoryCache L1 + Redis/Memory IDistributedCache L2 + ResponseCaching)
builder.Services.AddMemoryCache();
if (useRedis)
{
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = redisConfig;
        options.InstanceName = redisInstance;
    });
}
else
{
    builder.Services.AddDistributedMemoryCache();
}
builder.Services.AddResponseCaching();

// 5. Application Services, Real-Time SignalR (with optional Redis Backplane) & Notification Queue
builder.Services.AddScoped<ICacheService, CacheService>();
builder.Services.AddScoped<IStatisticsService, StatisticsService>();
builder.Services.AddSingleton<INotificationService, NotificationService>();
builder.Services.AddSingleton<INotificationQueue, HybridNotificationQueue>();
builder.Services.AddHostedService<NotificationDispatcherWorker>();
builder.Services.AddSingleton<IChatPresenceTracker, ChatPresenceTracker>();
builder.Services.AddScoped<IConsultationChatService, ConsultationChatService>();

var signalrBuilder = builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 32 * 1024;
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
});
if (useRedis)
{
    signalrBuilder.AddStackExchangeRedis(redisConfig, options =>
    {
        options.Configuration.ChannelPrefix = RedisChannel.Literal("consulthub");
    });
}

// 6. MVC + Global Anti-CSRF + Cache Profiles + Clean UTF-8 Vietnamese HTML Encoding
builder.Services.Configure<WebEncoderOptions>(options =>
{
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All);
});
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.CacheProfiles.Add("Public30", new CacheProfile
    {
        Duration = 30,
        Location = ResponseCacheLocation.Any,
        VaryByQueryKeys = new[] { "*" }
    });
});

var app = builder.Build();

// Initialize DB (with retry for containerized Postgres cold start) + Seed Data
var dataDir = Path.Combine(app.Environment.ContentRootPath, "Data");
Directory.CreateDirectory(dataDir);

for (var attempt = 1; ; attempt++)
{
    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (db.Database.IsSqlite())
        {
            await db.Database.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }
        await DbInitializer.SeedAsync(scope.ServiceProvider);
        break;
    }
    catch (Exception ex) when (attempt < 6)
    {
        app.Logger.LogWarning(ex, "Database initialization attempt {Attempt}/6 failed; retrying in 1.5s...", attempt);
        await Task.Delay(1500);
    }
}

// Configure HTTP Request Pipeline
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.MapStaticAssets();
app.UseRouting();
app.UseResponseCaching();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", (InfrastructureStatus infra, INotificationQueue queue) =>
{
    var metrics = queue.GetMetrics();
    return Results.Ok(new
    {
        status = "Healthy",
        database = infra.DatabaseProvider,
        cache = infra.CacheProvider,
        signalrBackplane = infra.SignalRBackplane,
        messaging = metrics.ActiveProvider,
        queue = metrics
    });
});

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();
app.MapHub<ConsultationHub>("/hubs/consultation");

app.Run();

public partial class Program { }
