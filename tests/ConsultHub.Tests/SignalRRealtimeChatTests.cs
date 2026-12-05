using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using ConsultHub.Data;
using ConsultHub.Models.Entities;
using ConsultHub.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConsultHub.Tests;

public class SignalRRealtimeChatTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public SignalRRealtimeChatTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SqliteWalMode_IsEnabledAndBusyTimeoutApplied()
    {
        // Ensure host is initialized
        using var _ = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var conn = db.Database.GetDbConnection();
        await conn.OpenAsync();

        await using var journalCmd = conn.CreateCommand();
        journalCmd.CommandText = "PRAGMA journal_mode;";
        var journalMode = (await journalCmd.ExecuteScalarAsync())?.ToString();
        Assert.Equal("wal", journalMode, ignoreCase: true);

        await using var timeoutCmd = conn.CreateCommand();
        timeoutCmd.CommandText = "PRAGMA busy_timeout;";
        var busyTimeout = Convert.ToInt32(await timeoutCmd.ExecuteScalarAsync());
        Assert.Equal(5000, busyTimeout);
    }

    [Fact]
    public async Task SignalR_TwoPartyRealTimeDelivery_DeliversDeltaMessageQuickly()
    {
        var sessionId = await GetSessionIdByCodeAsync("TV-2026-0003");
        var userCookie = await AuthenticateAndGetCookieHeaderAsync("user1@consulthub.vn", "User@123");
        var expertCookie = await AuthenticateAndGetCookieHeaderAsync("expert.psych@consulthub.vn", "Expert@123");

        await using var userHub = CreateHubConnection(userCookie);
        await using var expertHub = CreateHubConnection(expertCookie);

        var receivedTcs = new TaskCompletionSource<ChatSaveResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        expertHub.On<ChatSaveResult>("ReceiveMessage", res =>
        {
            if (res.Message.Content.Contains("Test SignalR realtime delta"))
            {
                receivedTcs.TrySetResult(res);
            }
        });

        await userHub.StartAsync();
        await expertHub.StartAsync();

        await userHub.InvokeAsync("JoinSession", sessionId);
        await expertHub.InvokeAsync("JoinSession", sessionId);

        var sw = Stopwatch.StartNew();
        var clientMsgId = Guid.NewGuid().ToString("N");
        var sendResult = await userHub.InvokeAsync<ChatSaveResult>(
            "SendMessage",
            sessionId,
            "Test SignalR realtime delta message",
            clientMsgId);

        var delivered = await receivedTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
        sw.Stop();

        Assert.False(sendResult.IsDuplicate);
        Assert.True(sendResult.ServerSaveMs >= 0);
        Assert.Equal("Test SignalR realtime delta message", delivered.Message.Content);
        Assert.Equal(clientMsgId, delivered.Message.ClientMessageId);
        Assert.True(sw.ElapsedMilliseconds < 2000, $"Expected fast local delivery, got {sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task SignalR_AntiIdorGuard_BlocksUnauthorizedUserFromJoiningOrSending()
    {
        var sessionId = await GetSessionIdByCodeAsync("TV-2026-0003");
        var outsiderCookie = await AuthenticateAndGetCookieHeaderAsync("user2@consulthub.vn", "User@123");

        await using var outsiderHub = CreateHubConnection(outsiderCookie);
        await outsiderHub.StartAsync();

        await Assert.ThrowsAsync<HubException>(() => outsiderHub.InvokeAsync("JoinSession", sessionId));
        await Assert.ThrowsAsync<HubException>(() => outsiderHub.InvokeAsync<ChatSaveResult>(
            "SendMessage",
            sessionId,
            "Unauthorized injection",
            Guid.NewGuid().ToString("N")));
    }

    [Fact]
    public async Task SignalR_IdempotentClientMessageId_DeduplicatesDuplicateSubmission()
    {
        var sessionId = await GetSessionIdByCodeAsync("TV-2026-0003");
        var userCookie = await AuthenticateAndGetCookieHeaderAsync("user1@consulthub.vn", "User@123");

        int beforeCount;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            beforeCount = await db.ConsultationMessages.CountAsync(m => m.SessionId == sessionId);
        }

        await using var userHub = CreateHubConnection(userCookie);
        await userHub.StartAsync();
        await userHub.InvokeAsync("JoinSession", sessionId);

        var clientMsgId = $"dedup-{Guid.NewGuid():N}";
        var first = await userHub.InvokeAsync<ChatSaveResult>("SendMessage", sessionId, "Idempotent payload", clientMsgId);
        var second = await userHub.InvokeAsync<ChatSaveResult>("SendMessage", sessionId, "Idempotent payload", clientMsgId);

        Assert.False(first.IsDuplicate);
        Assert.True(second.IsDuplicate);
        Assert.Equal(first.Message.Id, second.Message.Id);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var afterCount = await db.ConsultationMessages.CountAsync(m => m.SessionId == sessionId);
            Assert.Equal(beforeCount + 1, afterCount);
        }
    }

    [Fact]
    public async Task CursorHistoryEndpoint_PaginatesChronologicallyWithZeroDuplicates()
    {
        var sessionId = await GetSessionIdByCodeAsync("TV-2026-0001");
        var (client, _) = await AuthenticateClientAsync("user1@consulthub.vn", "User@123");

        // TV-2026-0001 has 3 seeded messages; take=2 should yield HasMore=true + NextBeforeId
        var page1 = await client.GetFromJsonAsync<ChatHistoryPageDto>($"/Consultations/History/{sessionId}?take=2");
        Assert.NotNull(page1);
        Assert.Equal(2, page1!.Messages.Count);
        Assert.True(page1.HasMore);
        Assert.NotNull(page1.NextBeforeId);
        Assert.True(page1.Messages[0].Id < page1.Messages[1].Id);

        var page2 = await client.GetFromJsonAsync<ChatHistoryPageDto>(
            $"/Consultations/History/{sessionId}?beforeId={page1.NextBeforeId}&take=2");
        Assert.NotNull(page2);
        Assert.Single(page2!.Messages);
        Assert.False(page2.HasMore);
        Assert.True(page2.Messages[0].Id < page1.Messages[0].Id);
    }

    [Fact]
    public async Task SignalR_PendingSessionExpertReply_TransitionsToInProgressAndMarksRead()
    {
        var sessionId = await GetSessionIdByCodeAsync("TV-2026-0004");
        var expertCookie = await AuthenticateAndGetCookieHeaderAsync("expert.legal@consulthub.vn", "Expert@123");

        await using var expertHub = CreateHubConnection(expertCookie);
        var statusChangedTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        expertHub.On<StatusChangedPayload>("SessionStatusChanged", payload =>
        {
            statusChangedTcs.TrySetResult(payload.Status);
        });

        await expertHub.StartAsync();
        await expertHub.InvokeAsync("JoinSession", sessionId);

        var reply = await expertHub.InvokeAsync<ChatSaveResult>(
            "SendMessage",
            sessionId,
            "Luật sư đã tiếp nhận hồ sơ Founders Agreement của bạn.",
            Guid.NewGuid().ToString("N"));

        var newStatus = await statusChangedTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(ConsultationStatus.InProgress, reply.StatusChangedTo);
        Assert.Equal("InProgress", newStatus);

        // Owner opens room -> expert message becomes IsRead = true
        var userCookie = await AuthenticateAndGetCookieHeaderAsync("user3@consulthub.vn", "User@123");
        await using var userHub = CreateHubConnection(userCookie);
        await userHub.StartAsync();
        await userHub.InvokeAsync("JoinSession", sessionId);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await db.ConsultationMessages.AsNoTracking().FirstAsync(m => m.Id == reply.Message.Id);
        Assert.True(saved.IsRead);
        Assert.NotNull(saved.ReadAt);
    }

    [Fact]
    public void ChatPresenceTracker_DeduplicatesMultiTabPresenceAndEnforcesRateLimit()
    {
        var tracker = new ChatPresenceTracker();

        var afterTab1 = tracker.UserConnected("conn-1", 42, "u1", "Nguyễn Văn A");
        var afterTab2 = tracker.UserConnected("conn-2", 42, "u1", "Nguyễn Văn A");
        Assert.Single(afterTab1);
        Assert.Single(afterTab2);

        // Closing one tab keeps user online
        var drop1 = tracker.UserDisconnected("conn-1");
        Assert.NotNull(drop1);
        Assert.Single(drop1!.Value.Remaining);

        // Closing last tab removes user
        var drop2 = tracker.UserDisconnected("conn-2");
        Assert.NotNull(drop2);
        Assert.Empty(drop2!.Value.Remaining);

        // Rate limiter allows up to maxMessages then blocks
        for (int i = 0; i < 5; i++)
        {
            Assert.True(tracker.TryConsumeRateLimit("rate-user", maxMessages: 5, windowSeconds: 30));
        }
        Assert.False(tracker.TryConsumeRateLimit("rate-user", maxMessages: 5, windowSeconds: 30));
    }

    [Fact]
    public async Task SignalR_CrossRoomNotification_PushesToRecipientPersonalChannelWithoutJoiningRoom()
    {
        var s7Id = await GetSessionIdByCodeAsync("TV-2026-0007");
        var expertCookie = await AuthenticateAndGetCookieHeaderAsync("expert.it@consulthub.vn", "Expert@123");
        var user2Cookie = await AuthenticateAndGetCookieHeaderAsync("user2@consulthub.vn", "User@123");

        // Expert connects globally WITHOUT calling JoinSession on s7Id
        await using var expertHub = CreateHubConnection(expertCookie);
        var notifTcs = new TaskCompletionSource<ChatRoomNotificationEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        expertHub.On<ChatRoomNotificationEvent>("ReceiveRoomNotification", evt =>
        {
            if (evt.SessionId == s7Id && evt.Preview.Contains("Ping cross-room bell"))
            {
                notifTcs.TrySetResult(evt);
            }
        });
        await expertHub.StartAsync();

        await using var user2Hub = CreateHubConnection(user2Cookie);
        await user2Hub.StartAsync();
        await user2Hub.InvokeAsync("JoinSession", s7Id);
        await user2Hub.InvokeAsync<ChatSaveResult>(
            "SendMessage",
            s7Id,
            "Ping cross-room bell notification",
            Guid.NewGuid().ToString("N"));

        var received = await notifTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal("TV-2026-0007", received.SessionCode);
        Assert.Equal("NewMessage", received.EventType);
        Assert.True(received.RoomUnreadCount >= 1);
        Assert.True(received.TotalUnreadMessages >= 1);
    }

    [Fact]
    public async Task UnreadSummaryEndpoint_ReturnsUnreadAndWaitingCounts_AndClearsAfterRead()
    {
        var s8Id = await GetSessionIdByCodeAsync("TV-2026-0008");
        var user1Cookie = await AuthenticateAndGetCookieHeaderAsync("user1@consulthub.vn", "User@123");
        var (expertClient, _) = await AuthenticateClientAsync("expert.it@consulthub.vn", "Expert@123");

        // Ensure there is an unread message from user1 in TV-2026-0008
        await using (var user1Hub = CreateHubConnection(user1Cookie))
        {
            await user1Hub.StartAsync();
            await user1Hub.InvokeAsync("JoinSession", s8Id);
            await user1Hub.InvokeAsync<ChatSaveResult>(
                "SendMessage",
                s8Id,
                "Unread summary check message",
                Guid.NewGuid().ToString("N"));
        }

        var beforeSummary = await expertClient.GetFromJsonAsync<UnreadSummaryDto>("/Consultations/UnreadSummary");
        Assert.NotNull(beforeSummary);
        Assert.True(beforeSummary!.TotalUnreadMessages >= 1);
        Assert.Contains(beforeSummary.Items, item => item.SessionId == s8Id && item.UnreadCount >= 1);

        // Opening room details marks messages read for expert
        var detailsResp = await expertClient.GetAsync($"/Consultations/Details/{s8Id}");
        detailsResp.EnsureSuccessStatusCode();

        var afterSummary = await expertClient.GetFromJsonAsync<UnreadSummaryDto>("/Consultations/UnreadSummary");
        Assert.NotNull(afterSummary);
        Assert.DoesNotContain(afterSummary!.Items, item => item.SessionId == s8Id && item.UnreadCount > 0);
    }

    [Fact]
    public async Task ConsultationsIndex_DisplaysMultiRoomInboxWithUnreadAndWaitingFilters()
    {
        var (expertClient, _) = await AuthenticateClientAsync("expert.it@consulthub.vn", "Expert@123");

        var inboxResp = await expertClient.GetAsync("/Consultations");
        inboxResp.EnsureSuccessStatusCode();
        var inboxHtml = await inboxResp.Content.ReadAsStringAsync();

        Assert.Contains("TV-2026-0007", inboxHtml);
        Assert.Contains("TV-2026-0008", inboxHtml);
        Assert.Contains("Đang chờ", inboxHtml);
        Assert.Contains("Chưa đọc", inboxHtml);

        var pendingResp = await expertClient.GetAsync("/Consultations?status=Pending");
        pendingResp.EnsureSuccessStatusCode();
        var pendingHtml = await pendingResp.Content.ReadAsStringAsync();

        Assert.Contains("TV-2026-0007", pendingHtml);
        Assert.DoesNotContain("TV-2026-0001", pendingHtml);
    }

    [Fact]
    public async Task BookingNewConsultation_EnqueuesJobAndDeliversRealTimeNotificationToConsultant()
    {
        var expertCookie = await AuthenticateAndGetCookieHeaderAsync("expert.it@consulthub.vn", "Expert@123");
        var (userClient, userCookieHeader) = await AuthenticateClientAsync("user1@consulthub.vn", "User@123");

        int expItId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            expItId = await db.ExpertProfiles
                .Where(e => e.User.Email == "expert.it@consulthub.vn")
                .Select(e => e.Id)
                .FirstAsync();
        }

        await using var expertHub = CreateHubConnection(expertCookie);
        var bookedTcs = new TaskCompletionSource<ChatRoomNotificationEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        expertHub.On<ChatRoomNotificationEvent>("ReceiveRoomNotification", evt =>
        {
            if (evt.EventType == "NewSession" && evt.Subject.Contains("SignalR Queue Booking Test"))
            {
                bookedTcs.TrySetResult(evt);
            }
        });
        await expertHub.StartAsync();

        var createGet = await userClient.GetAsync("/Consultations/Create");
        createGet.EnsureSuccessStatusCode();
        var createHtml = await createGet.Content.ReadAsStringAsync();
        var tokenMatch = Regex.Match(createHtml, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        Assert.True(tokenMatch.Success, "Anti-forgery token not found on /Consultations/Create.");

        var jar = new CookieContainer();
        foreach (var kv in userCookieHeader.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = kv.IndexOf('=');
            if (eq > 0)
            {
                jar.Add(new Uri("http://localhost"), new Cookie(kv[..eq], kv[(eq + 1)..]));
            }
        }
        if (createGet.Headers.TryGetValues("Set-Cookie", out var antiCookies))
        {
            foreach (var c in antiCookies)
            {
                jar.SetCookies(new Uri("http://localhost"), c);
            }
        }

        var postReq = new HttpRequestMessage(HttpMethod.Post, "/Consultations/Create")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["ExpertProfileId"] = expItId.ToString(),
                ["Subject"] = "SignalR Queue Booking Test",
                ["Description"] = "Kiểm tra hàng đợi NotificationQueue khi user đặt lịch tư vấn mới.",
                ["ScheduledAt"] = DateTime.Now.AddDays(1).ToString("yyyy-MM-ddTHH:mm"),
                ["IsUrgent"] = "true",
                ["__RequestVerificationToken"] = tokenMatch.Groups[1].Value
            })
        };
        postReq.Headers.Remove("Cookie");
        postReq.Headers.Add("Cookie", jar.GetCookieHeader(new Uri("http://localhost")));

        var postResp = await userClient.SendAsync(postReq);
        Assert.Equal(HttpStatusCode.Redirect, postResp.StatusCode);

        var received = await bookedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("NewSession", received.EventType);
        Assert.True(received.IsUrgent);
        Assert.Contains("SignalR Queue Booking Test", received.Subject);

        var queue = _factory.Services.GetRequiredService<INotificationQueue>();
        var metrics = queue.GetMetrics();
        Assert.True(metrics.ProcessedCount >= 1);

        var notifService = _factory.Services.GetRequiredService<INotificationService>();
        Assert.Contains(notifService.GetRecentNotifications(20), n => n.RecipientEmail == "expert.it@consulthub.vn" && n.Subject.Contains(received.SessionCode));
    }

    [Fact]
    public async Task NotificationQueue_TracksEnqueuedAndProcessedMetricsCleanly()
    {
        var queue = new ChannelNotificationQueue(capacity: 10);
        await queue.EnqueueAsync(new UnreadSummarySyncJob("user-a", false));
        await queue.EnqueueAsync(new UnreadSummarySyncJob("user-b", true));

        Assert.Equal(2, queue.GetMetrics().EnqueuedCount);
        Assert.Equal(2, queue.GetMetrics().PendingCount);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var dequeued = new List<NotificationJob>();
        await foreach (var job in queue.DequeueAllAsync(cts.Token))
        {
            dequeued.Add(job);
            if (dequeued.Count == 1)
            {
                queue.RecordProcessed(1.25);
            }
            else
            {
                queue.RecordFailed();
                break;
            }
        }

        var metrics = queue.GetMetrics();
        Assert.Equal(2, metrics.EnqueuedCount);
        Assert.Equal(1, metrics.ProcessedCount);
        Assert.Equal(1, metrics.FailedCount);
        Assert.Equal(0, metrics.PendingCount);
    }

    [Fact]
    public void NotificationEnvelope_RoundTripsAllFourJobTypesWithExpectedRoutingKeys()
    {
        NotificationJob[] jobs =
        [
            new ConsultationBookedJob(1, "TV-2026-0099", "Subj", "u1", "User 1", "e1", "e1@test.vn", "Desc", true, DateTime.UtcNow),
            new ConsultationMessageSentJob(2, "u1", "User 1", "Hello", DateTime.UtcNow),
            new ConsultationStatusChangedJob(3, "TV-2026-0098", "Subj", "u1@test.vn", "u1", "InProgress"),
            new UnreadSummarySyncJob("u1", false)
        ];

        var expectedKeys = new[]
        {
            "consultation.booked",
            "consultation.message.sent",
            "consultation.status.changed",
            "consultation.unread.sync"
        };

        for (var i = 0; i < jobs.Length; i++)
        {
            var envelope = NotificationEnvelope.Wrap(jobs[i]);
            Assert.Equal(expectedKeys[i], envelope.RoutingKey);
            var bytes = envelope.ToUtf8Bytes();
            var decodedEnv = NotificationEnvelope.FromUtf8Bytes(bytes);
            Assert.NotNull(decodedEnv);
            var restored = NotificationEnvelope.Unwrap(decodedEnv!);
            Assert.NotNull(restored);
            Assert.Equal(jobs[i].EventType, restored!.EventType);
        }
    }

    [Fact]
    public async Task HealthEndpoint_Returns200AndActiveInfrastructureProviders()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/health");
        resp.EnsureSuccessStatusCode();

        var json = await resp.Content.ReadAsStringAsync();
        Assert.Contains("Healthy", json);
        Assert.Contains("SQLite (WAL)", json);
        Assert.Contains("InMemoryChannel", json);
    }

    [Fact]
    public async Task HybridNotificationQueue_AutoModeFallsBackGracefullyToInMemoryWhenBrokerUnreachable()
    {
        var opts = Microsoft.Extensions.Options.Options.Create(new MessagingOptions
        {
            Provider = "Auto",
            RabbitMQ = new RabbitMqOptions
            {
                HostName = "127.0.0.1",
                Port = 15999
            }
        });

        await using var hybrid = new HybridNotificationQueue(
            opts,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<HybridNotificationQueue>.Instance);

        var connected = await hybrid.InitializeBrokerAsync();
        Assert.False(connected);

        var metrics = hybrid.GetMetrics();
        Assert.Contains("Fallback", metrics.ActiveProvider);

        await hybrid.EnqueueAsync(new UnreadSummarySyncJob("u-fallback", false));
        Assert.Equal(1, hybrid.GetMetrics().EnqueuedCount);
    }

    [Fact]
    public async Task ExpertDashboard_RequiresExpertOrAdminRole_BlocksRegularUser()
    {
        var (userClient, _) = await AuthenticateClientAsync("user1@consulthub.vn", "User@123");
        var resp = await userClient.GetAsync("/Consultations/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("/Account/AccessDenied", resp.Headers.Location?.ToString());

        var (expertClient, _) = await AuthenticateClientAsync("expert.it@consulthub.vn", "Expert@123");
        var okResp = await expertClient.GetAsync("/Consultations/Dashboard");
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
        var html = await okResp.Content.ReadAsStringAsync();
        Assert.Contains("Dashboard Tư vấn viên", html);
        Assert.Contains("Tuần vừa rồi đã tư vấn", html);
    }

    [Fact]
    public async Task ExpertDashboardData_ReturnsRealCountsAndSyncsImmediatelyWhenUserBooksNewSession()
    {
        var (expertClient, _) = await AuthenticateClientAsync("expert.it@consulthub.vn", "Expert@123");
        var (userClient, userCookieHeader) = await AuthenticateClientAsync("user1@consulthub.vn", "User@123");

        var before = await expertClient.GetFromJsonAsync<ConsultHub.Models.ViewModels.ExpertDashboardViewModel>("/Consultations/DashboardData");
        Assert.NotNull(before);
        Assert.Equal(7, before!.Days.Count);

        int expItId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            expItId = await db.ExpertProfiles
                .Where(e => e.User.Email == "expert.it@consulthub.vn")
                .Select(e => e.Id)
                .FirstAsync();
        }

        var createGet = await userClient.GetAsync("/Consultations/Create");
        createGet.EnsureSuccessStatusCode();
        var createHtml = await createGet.Content.ReadAsStringAsync();
        var tokenMatch = Regex.Match(createHtml, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        Assert.True(tokenMatch.Success);

        var jar = new CookieContainer();
        foreach (var kv in userCookieHeader.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = kv.IndexOf('=');
            if (eq > 0) jar.Add(new Uri("http://localhost"), new Cookie(kv[..eq], kv[(eq + 1)..]));
        }
        if (createGet.Headers.TryGetValues("Set-Cookie", out var antiCookies))
        {
            foreach (var c in antiCookies) jar.SetCookies(new Uri("http://localhost"), c);
        }

        var scheduledToday = DateTime.Now.Date.AddHours(Math.Min(22, DateTime.Now.Hour + 1)).AddMinutes(30);
        var postReq = new HttpRequestMessage(HttpMethod.Post, "/Consultations/Create")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["ExpertProfileId"] = expItId.ToString(),
                ["Subject"] = "Live Calendar Sync Consultation",
                ["Description"] = "Kiểm tra đồng bộ lịch đặt thật vào Outlook Weekly Calendar của chuyên gia.",
                ["ScheduledAt"] = scheduledToday.ToString("yyyy-MM-ddTHH:mm"),
                ["IsUrgent"] = "true",
                ["__RequestVerificationToken"] = tokenMatch.Groups[1].Value
            })
        };
        postReq.Headers.Remove("Cookie");
        postReq.Headers.Add("Cookie", jar.GetCookieHeader(new Uri("http://localhost")));

        var postResp = await userClient.SendAsync(postReq);
        Assert.Equal(HttpStatusCode.Redirect, postResp.StatusCode);

        var after = await expertClient.GetFromJsonAsync<ConsultHub.Models.ViewModels.ExpertDashboardViewModel>("/Consultations/DashboardData");
        Assert.NotNull(after);
        Assert.Equal(before.TodayRemainingCount + 1, after!.TodayRemainingCount);
        Assert.Equal(before.TodayTotalCount + 1, after.TodayTotalCount);

        var todayCol = after.Days.FirstOrDefault(d => d.IsToday);
        Assert.NotNull(todayCol);
        Assert.Contains(todayCol!.Events, e => e.Subject == "Live Calendar Sync Consultation");
    }

    private sealed record StatusChangedPayload(int SessionId, string Status);

    private async Task<int> GetSessionIdByCodeAsync(string code)
    {
        using var _ = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.ConsultationSessions
            .Where(s => s.Code == code)
            .Select(s => s.Id)
            .FirstAsync();
    }

    private HubConnection CreateHubConnection(string cookieHeader)
    {
        return new HubConnectionBuilder()
            .WithUrl("http://localhost/hubs/consultation", options =>
            {
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Headers.Add("Cookie", cookieHeader);
            })
            .Build();
    }

    private async Task<string> AuthenticateAndGetCookieHeaderAsync(string email, string password)
    {
        var (_, cookieHeader) = await AuthenticateClientAsync(email, password);
        return cookieHeader;
    }

    private async Task<(HttpClient Client, string CookieHeader)> AuthenticateClientAsync(string email, string password)
    {
        var cookies = new CookieContainer();
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = false,
            AllowAutoRedirect = false
        });

        var loginGet = await client.GetAsync("/Account/Login");
        loginGet.EnsureSuccessStatusCode();
        if (loginGet.Headers.TryGetValues("Set-Cookie", out var getCookies))
        {
            foreach (var c in getCookies)
            {
                cookies.SetCookies(new Uri("http://localhost"), c);
            }
        }

        var loginHtml = await loginGet.Content.ReadAsStringAsync();
        var match = Regex.Match(loginHtml, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        Assert.True(match.Success, "Anti-forgery token not found.");

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["RememberMe"] = "false",
            ["__RequestVerificationToken"] = match.Groups[1].Value
        });

        var req = new HttpRequestMessage(HttpMethod.Post, "/Account/Login") { Content = form };
        req.Headers.Add("Cookie", cookies.GetCookieHeader(new Uri("http://localhost")));
        var postResp = await client.SendAsync(req);

        Assert.True(
            postResp.StatusCode == HttpStatusCode.Redirect || postResp.StatusCode == HttpStatusCode.OK,
            $"Unexpected login status {postResp.StatusCode}");

        if (postResp.Headers.TryGetValues("Set-Cookie", out var postCookies))
        {
            foreach (var c in postCookies)
            {
                cookies.SetCookies(new Uri("http://localhost"), c);
            }
        }

        var cookieHeader = cookies.GetCookieHeader(new Uri("http://localhost"));
        client.DefaultRequestHeaders.Add("Cookie", cookieHeader);
        return (client, cookieHeader);
    }
}
