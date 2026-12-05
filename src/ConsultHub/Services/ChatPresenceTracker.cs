using System.Collections.Concurrent;

namespace ConsultHub.Services;

public sealed record OnlineParticipantDto(string UserId, string FullName);

public interface IChatPresenceTracker
{
    IReadOnlyList<OnlineParticipantDto> UserConnected(string connectionId, int sessionId, string userId, string fullName);
    (int SessionId, IReadOnlyList<OnlineParticipantDto> Remaining)? UserDisconnected(string connectionId);
    IReadOnlyList<OnlineParticipantDto> GetOnlineUsers(int sessionId);
    bool TryGetConnectionInfo(string connectionId, out int sessionId, out string userId, out string fullName);
    bool TryConsumeRateLimit(string userId, int maxMessages = 20, int windowSeconds = 30);
}

/// <summary>
/// Thread-safe in-memory tracker for SignalR room presence, typing membership,
/// and per-user sliding-window rate limiting without incurring SQLite writes.
/// </summary>
public sealed class ChatPresenceTracker : IChatPresenceTracker
{
    private sealed record ConnectionState(int SessionId, string UserId, string FullName);

    private readonly ConcurrentDictionary<string, ConnectionState> _connections = new();
    private readonly ConcurrentDictionary<int, ConcurrentDictionary<string, ConcurrentDictionary<string, byte>>> _sessionUsers = new();
    private readonly ConcurrentDictionary<string, string> _userNames = new();
    private readonly ConcurrentDictionary<string, Queue<DateTime>> _rateWindows = new();

    public IReadOnlyList<OnlineParticipantDto> UserConnected(string connectionId, int sessionId, string userId, string fullName)
    {
        _userNames[userId] = fullName;
        _connections[connectionId] = new ConnectionState(sessionId, userId, fullName);

        var usersInSession = _sessionUsers.GetOrAdd(sessionId, _ => new ConcurrentDictionary<string, ConcurrentDictionary<string, byte>>());
        var connIds = usersInSession.GetOrAdd(userId, _ => new ConcurrentDictionary<string, byte>());
        connIds[connectionId] = 0;

        return GetOnlineUsers(sessionId);
    }

    public (int SessionId, IReadOnlyList<OnlineParticipantDto> Remaining)? UserDisconnected(string connectionId)
    {
        if (!_connections.TryRemove(connectionId, out var state))
        {
            return null;
        }

        if (_sessionUsers.TryGetValue(state.SessionId, out var usersInSession) &&
            usersInSession.TryGetValue(state.UserId, out var connIds))
        {
            connIds.TryRemove(connectionId, out _);
            if (connIds.IsEmpty)
            {
                usersInSession.TryRemove(state.UserId, out _);
            }
            if (usersInSession.IsEmpty)
            {
                _sessionUsers.TryRemove(state.SessionId, out _);
            }
        }

        return (state.SessionId, GetOnlineUsers(state.SessionId));
    }

    public IReadOnlyList<OnlineParticipantDto> GetOnlineUsers(int sessionId)
    {
        if (!_sessionUsers.TryGetValue(sessionId, out var usersInSession))
        {
            return Array.Empty<OnlineParticipantDto>();
        }

        return usersInSession
            .Where(kv => !kv.Value.IsEmpty)
            .Select(kv => new OnlineParticipantDto(
                kv.Key,
                _userNames.TryGetValue(kv.Key, out var name) ? name : "Người dùng"))
            .OrderBy(p => p.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public bool TryGetConnectionInfo(string connectionId, out int sessionId, out string userId, out string fullName)
    {
        if (_connections.TryGetValue(connectionId, out var state))
        {
            sessionId = state.SessionId;
            userId = state.UserId;
            fullName = state.FullName;
            return true;
        }

        sessionId = 0;
        userId = string.Empty;
        fullName = string.Empty;
        return false;
    }

    public bool TryConsumeRateLimit(string userId, int maxMessages = 20, int windowSeconds = 30)
    {
        var now = DateTime.UtcNow;
        var cutoff = now.AddSeconds(-windowSeconds);
        var queue = _rateWindows.GetOrAdd(userId, _ => new Queue<DateTime>());

        lock (queue)
        {
            while (queue.Count > 0 && queue.Peek() < cutoff)
            {
                queue.Dequeue();
            }

            if (queue.Count >= maxMessages)
            {
                return false;
            }

            queue.Enqueue(now);
            return true;
        }
    }
}
