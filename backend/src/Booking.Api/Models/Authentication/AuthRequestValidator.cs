using System.Net.Mail;
using FluentValidation;
using FluentValidation.Results;

namespace Booking.Api.Models.Authentication;

public static class AuthRequestValidator
{
    public static IDictionary<string, string[]> ValidateRegistration(RegisterRequest request) =>
        new RegisterRequestValidator().Validate(request).ToDictionary();

    public static IDictionary<string, string[]> ValidateLogin(LoginRequest request) =>
        new LoginRequestValidator().Validate(request).ToDictionary();

    public static bool IsValidEmailAddress(string email) => IsValidEmail(email);

    internal static bool IsValidEmail(string email) =>
        !string.IsNullOrWhiteSpace(email)
        && email.Length <= 254
        && MailAddress.TryCreate(email.Trim(), out var parsed)
        && string.Equals(parsed.Address, email.Trim(), StringComparison.OrdinalIgnoreCase);
}

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(request => request.FullName)
            .NotEmpty().WithMessage("Full name is required.")
            .MaximumLength(120).WithMessage("Full name must be 120 characters or fewer.");
        RuleFor(request => request.Email)
            .Must(AuthRequestValidator.IsValidEmail)
            .WithMessage("A valid email address is required.");
        RuleFor(request => request.Password)
            .Must(password => !string.IsNullOrEmpty(password) && password.Length >= 8)
            .WithMessage("Password must be at least 8 characters.")
            .Must(password => password is null || password.Length <= 128)
            .WithMessage("Password must be 128 characters or fewer.");
        RuleFor(request => request.ConfirmPassword)
            .Equal(request => request.Password)
            .WithMessage("Password confirmation does not match.");
        RuleFor(request => request.Role)
            .Must(role => role is not null &&
                (role.Equals("Customer", StringComparison.OrdinalIgnoreCase) ||
                 role.Equals("Provider", StringComparison.OrdinalIgnoreCase)))
            .WithMessage("Role must be Customer or Provider.");
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(request => request.Email)
            .Must(AuthRequestValidator.IsValidEmail)
            .WithMessage("A valid email address is required.");
        RuleFor(request => request.Password)
            .NotEmpty().WithMessage("Password is required.");
    }
}
