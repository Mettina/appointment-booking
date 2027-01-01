using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Booking.Api.Services.RefreshTokens;

public sealed record IssuedRefreshToken(string Token, DateTimeOffset ExpiresAtUtc);

public sealed class InMemoryRefreshTokenStore
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromDays(7);
    private readonly ConcurrentDictionary<string, RefreshSession> _sessions = new(StringComparer.Ordinal);

    public IssuedRefreshToken Issue(Guid userId)
    {
        RemoveExpiredSessions();

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        var expiresAt = DateTimeOffset.UtcNow.Add(TokenLifetime);
        _sessions[Hash(token)] = new RefreshSession(userId, expiresAt);
        return new IssuedRefreshToken(token, expiresAt);
    }

    public bool TryConsume(string token, out Guid userId)
    {
        userId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(token) || !_sessions.TryRemove(Hash(token), out var session))
        {
            return false;
        }

        if (session.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            return false;
        }

        userId = session.UserId;
        return true;
    }

    public bool RevokeForUser(string token, Guid userId)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var tokenHash = Hash(token);
        if (!_sessions.TryGetValue(tokenHash, out var session) ||
            session.UserId != userId ||
            !_sessions.TryRemove(tokenHash, out _))
        {
            return false;
        }

        return true;
    }

    public void RevokeAllForUser(Guid userId)
    {
        foreach (var (tokenHash, session) in _sessions)
        {
            if (session.UserId == userId)
            {
                _sessions.TryRemove(tokenHash, out _);
            }
        }
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private void RemoveExpiredSessions()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var (tokenHash, session) in _sessions)
        {
            if (session.ExpiresAtUtc <= now)
            {
                _sessions.TryRemove(tokenHash, out _);
            }
        }
    }

    private sealed record RefreshSession(Guid UserId, DateTimeOffset ExpiresAtUtc);
}
