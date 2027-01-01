using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Booking.Api.Services.Administration;

public sealed class AccountActionTokenStore
{
    private readonly ConcurrentDictionary<string, AccountActionToken> _tokens = new(StringComparer.Ordinal);

    public string Issue(Guid userId, AccountActionType type)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        _tokens[Hash(token)] = new AccountActionToken(
            userId,
            type,
            DateTimeOffset.UtcNow.AddHours(1));
        return token;
    }

    public bool TryConsume(string token, AccountActionType type, out Guid userId)
    {
        userId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var key = Hash(token);
        if (!_tokens.TryRemove(key, out var stored) ||
            stored.Type != type ||
            stored.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            return false;
        }

        userId = stored.UserId;
        return true;
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private sealed record AccountActionToken(
        Guid UserId,
        AccountActionType Type,
        DateTimeOffset ExpiresAtUtc);
}

public enum AccountActionType
{
    EmailVerification,
    PasswordReset
}
