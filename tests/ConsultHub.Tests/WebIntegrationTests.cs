using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ConsultHub.Tests;

public class CustomWebAppFactory : WebApplicationFactory<Program>, IDisposable
{
    private readonly string _tempDbPath;

    public CustomWebAppFactory()
    {
        _tempDbPath = Path.Combine(Path.GetTempPath(), $"consulthub_test_{Guid.NewGuid():N}.db");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={_tempDbPath}",
                ["Caching:Provider"] = "Memory",
                ["Messaging:Provider"] = "InMemory"
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && File.Exists(_tempDbPath))
        {
            try { File.Delete(_tempDbPath); } catch { /* ignore cleanup lock */ }
        }
    }
}

public class WebIntegrationTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public WebIntegrationTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Categories")]
    [InlineData("/Experts")]
    [InlineData("/Community")]
    [InlineData("/Home/About")]
    [InlineData("/Home/PublicStats")]
    public async Task PublicRoutes_ReturnSuccessAndSecurityHeaders(string url)
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
        Assert.Contains("nosniff", nosniff);
        Assert.True(response.Headers.TryGetValues("X-Frame-Options", out var xframe));
        Assert.Contains("DENY", xframe);
    }

    [Theory]
    [InlineData("/Experts/Filter?search=ASP.NET")]
    [InlineData("/Community/Filter?sortBy=views")]
    public async Task AjaxPartialEndpoints_Return200PartialHtml(string url)
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<html", html, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/Admin/Dashboard")]
    [InlineData("/Consultations")]
    public async Task ProtectedRoutes_RedirectUnauthenticatedUserToLogin(string url)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task AuthenticatedUser_CannotAccessAdminDashboard_WhileAdminCan()
    {
        // 1. Login as regular User
        var userClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = false
        });
        await LoginAsync(userClient, "user1@consulthub.vn", "User@123");

        var userAdminResp = await userClient.GetAsync("/Admin/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, userAdminResp.StatusCode);
        Assert.Contains("/Account/AccessDenied", userAdminResp.Headers.Location?.ToString());

        // 2. Login as Admin
        var adminClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = true
        });
        await LoginAsync(adminClient, "admin@consulthub.vn", "Admin@123");

        var firstDashboard = await adminClient.GetAsync("/Admin/Dashboard");
        Assert.Equal(HttpStatusCode.OK, firstDashboard.StatusCode);
        var html1 = await firstDashboard.Content.ReadAsStringAsync();
        Assert.Contains("Dashboard Thống kê", html1);

        // Second request should be CACHE HIT
        var secondDashboard = await adminClient.GetAsync("/Admin/Dashboard");
        var html2 = await secondDashboard.Content.ReadAsStringAsync();
        Assert.Contains("CACHE HIT", html2);
    }

    private static async Task LoginAsync(HttpClient client, string email, string password)
    {
        var loginGet = await client.GetAsync("/Account/Login");
        loginGet.EnsureSuccessStatusCode();
        var loginHtml = await loginGet.Content.ReadAsStringAsync();

        var match = Regex.Match(loginHtml, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        Assert.True(match.Success, "Anti-forgery token not found on login page.");
        var token = match.Groups[1].Value;

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["RememberMe"] = "false",
            ["__RequestVerificationToken"] = token
        });

        var postResp = await client.PostAsync("/Account/Login", form);
        Assert.True(
            postResp.StatusCode == HttpStatusCode.Redirect || postResp.StatusCode == HttpStatusCode.OK,
            $"Unexpected login status {postResp.StatusCode}");
    }
}
