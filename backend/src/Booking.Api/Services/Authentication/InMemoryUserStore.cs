using System.Collections.Concurrent;
using Booking.Api.Models.Authentication;
using Microsoft.AspNetCore.Identity;

namespace Booking.Api.Services.Authentication;

public sealed record UserAccount(
    Guid Id,
    string FullName,
    string Email,
    string Role,
    string PasswordHash,
    bool IsEmailVerified = false,
    bool IsActive = true);

public sealed class InMemoryUserStore(IPasswordHasher<UserAccount> passwordHasher)
{
    private readonly ConcurrentDictionary<string, UserAccount> _users = new(StringComparer.OrdinalIgnoreCase);

    public UserAccount? Create(RegisterRequest request)
    {
        var email = request.Email.Trim();
        var user = new UserAccount(
            Guid.NewGuid(),
            request.FullName.Trim(),
            email,
            request.Role.Equals("Provider", StringComparison.OrdinalIgnoreCase) ? "Provider" : "Customer",
            string.Empty);
        user = user with { PasswordHash = passwordHasher.HashPassword(user, request.Password) };

        return _users.TryAdd(email, user) ? user : null;
    }

    public UserAccount CreateAdmin(string fullName, string email, string password)
    {
        var existing = FindByEmail(email);
        if (existing is not null)
        {
            return existing.Role.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                ? existing
                : existing with { Role = "Admin", IsEmailVerified = true, IsActive = true };
        }

        var user = new UserAccount(
            Guid.NewGuid(),
            fullName.Trim(),
            email.Trim(),
            "Admin",
            string.Empty,
            true,
            true);
        user = user with { PasswordHash = passwordHasher.HashPassword(user, password) };
        _users.TryAdd(email.Trim(), user);
        return user;
    }

    public UserAccount? FindByEmail(string email) =>
        _users.TryGetValue(email.Trim(), out var user) ? user : null;

    public UserAccount? FindById(Guid id) =>
        _users.Values.FirstOrDefault(user => user.Id == id);

    public UserAccount? UpdateFullName(Guid id, string fullName)
    {
        var user = FindById(id);
        while (user is not null)
        {
            var updated = user with { FullName = fullName.Trim() };
            if (_users.TryUpdate(user.Email, updated, user))
            {
                return updated;
            }

            user = FindById(id);
        }

        return null;
    }

    public UserAccount[] GetAll() =>
        _users.Values
            .OrderBy(user => user.Email, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public UserAccount? UpdateActiveStatus(Guid id, bool isActive)
    {
        var user = FindById(id);
        if (user is null)
        {
            return null;
        }

        var updated = user with { IsActive = isActive };
        return _users.TryUpdate(user.Email, updated, user) ? updated : null;
    }

    public bool SetEmailVerified(Guid id)
    {
        var user = FindById(id);
        if (user is null)
        {
            return false;
        }

        return _users.TryUpdate(user.Email, user with { IsEmailVerified = true }, user);
    }

    public UserAccount? SetRole(Guid id, string role)
    {
        var user = FindById(id);
        if (user is null || role is not ("Customer" or "Provider" or "Admin"))
        {
            return null;
        }

        var updated = user with { Role = role };
        return _users.TryUpdate(user.Email, updated, user) ? updated : null;
    }

    public bool ResetPassword(Guid id, string newPassword)
    {
        var user = FindById(id);
        if (user is null)
        {
            return false;
        }

        var updated = user with
        {
            PasswordHash = passwordHasher.HashPassword(user, newPassword)
        };
        return _users.TryUpdate(user.Email, updated, user);
    }

    public bool VerifyPassword(UserAccount user, string password) =>
        passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
}
