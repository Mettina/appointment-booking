using FluentValidation;

namespace Booking.Api.Models.Appointments;

public static class RescheduleAppointmentRequestValidator
{
    public static IDictionary<string, string[]> Validate(RescheduleAppointmentRequest request) =>
        new RescheduleAppointmentFluentValidator().Validate(request).ToDictionary();
}

public sealed class RescheduleAppointmentFluentValidator : AbstractValidator<RescheduleAppointmentRequest>
{
    public RescheduleAppointmentFluentValidator()
    {
        RuleFor(request => request.StartsAtUtc)
            .Must(value => value.Offset == TimeSpan.Zero)
            .WithMessage("Start time must be supplied in UTC (use Z or +00:00).")
            .Must(value => value > DateTimeOffset.UtcNow)
            .When(request => request.StartsAtUtc.Offset == TimeSpan.Zero, ApplyConditionTo.CurrentValidator)
            .WithMessage("Start time must be in the future.");
    }
}
