using System.Net.Mail;

namespace Booking.Api.Models.Authentication;

public static class AuthRequestValidator
{
    private static readonly string[] AllowedRoles = ["Customer", "Provider"];

    public static Dictionary<string, string[]> ValidateRegistration(RegisterRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.FullName))
        {
            errors[nameof(request.FullName)] = ["Full name is required."];
        }
        else if (request.FullName.Trim().Length > 120)
        {
            errors[nameof(request.FullName)] = ["Full name must be 120 characters or fewer."];
        }

        if (!IsValidEmail(request.Email))
        {
            errors[nameof(request.Email)] = ["A valid email address is required."];
        }

        if (string.IsNullOrEmpty(request.Password) || request.Password.Length < 8)
        {
            errors[nameof(request.Password)] = ["Password must be at least 8 characters."];
        }
        else if (request.Password.Length > 128)
        {
            errors[nameof(request.Password)] = ["Password must be 128 characters or fewer."];
        }

        if (!string.Equals(request.Password, request.ConfirmPassword, StringComparison.Ordinal))
        {
            errors[nameof(request.ConfirmPassword)] = ["Password confirmation does not match."];
        }

        if (!AllowedRoles.Contains(request.Role, StringComparer.OrdinalIgnoreCase))
        {
            errors[nameof(request.Role)] = ["Role must be Customer or Provider."];
        }

        return errors;
    }

    public static Dictionary<string, string[]> ValidateLogin(LoginRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (!IsValidEmail(request.Email))
        {
            errors[nameof(request.Email)] = ["A valid email address is required."];
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            errors[nameof(request.Password)] = ["Password is required."];
        }

        return errors;
    }

    public static bool IsValidEmailAddress(string email) => IsValidEmail(email);

    private static bool IsValidEmail(string email) =>
        !string.IsNullOrWhiteSpace(email)
        && email.Length <= 254
        && MailAddress.TryCreate(email.Trim(), out var parsed)
        && string.Equals(parsed.Address, email.Trim(), StringComparison.OrdinalIgnoreCase);
}
