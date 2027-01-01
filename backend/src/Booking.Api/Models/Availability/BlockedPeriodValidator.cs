using FluentValidation;

namespace Booking.Api.Models.Availability;

public static class BlockedPeriodValidator
{
    public static IDictionary<string, string[]> Validate(BlockedPeriodRequest request) =>
        new BlockedPeriodFluentValidator().Validate(request).ToDictionary();
}

public sealed class BlockedPeriodFluentValidator : AbstractValidator<BlockedPeriodRequest>
{
    public BlockedPeriodFluentValidator()
    {
        RuleFor(request => request.EndsAt)
            .GreaterThan(request => request.StartsAt)
            .WithMessage("End time must be later than start time.");
        RuleFor(request => request.Reason).MaximumLength(250)
            .WithMessage("Reason must be 250 characters or fewer.");
    }
}
