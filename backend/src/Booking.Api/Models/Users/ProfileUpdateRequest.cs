using FluentValidation;

namespace Booking.Api.Models.Users;

public sealed record ProfileUpdateRequest(string FullName);

public static class ProfileUpdateValidator
{
    public static IDictionary<string, string[]> Validate(ProfileUpdateRequest request) =>
        new ProfileUpdateFluentValidator().Validate(request).ToDictionary();
}

public sealed class ProfileUpdateFluentValidator : AbstractValidator<ProfileUpdateRequest>
{
    public ProfileUpdateFluentValidator()
    {
        RuleFor(request => request.FullName)
            .NotEmpty().WithMessage("Full name is required.")
            .MaximumLength(120).WithMessage("Full name must be 120 characters or fewer.");
    }
}
