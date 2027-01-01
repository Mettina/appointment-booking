using FluentValidation;

namespace Booking.Api.Models.Appointments;

public static class BookAppointmentRequestValidator
{
    public static IDictionary<string, string[]> Validate(BookAppointmentRequest request) =>
        new BookAppointmentFluentValidator().Validate(request).ToDictionary();
}

public sealed class BookAppointmentFluentValidator : AbstractValidator<BookAppointmentRequest>
{
    public BookAppointmentFluentValidator()
    {
        RuleFor(request => request.ProviderId).NotEmpty().WithMessage("ProviderId is required.");
        RuleFor(request => request.ServiceId).NotEmpty().WithMessage("ServiceId is required.");
        RuleFor(request => request.StartsAtUtc)
            .Must(value => value.Offset == TimeSpan.Zero)
            .WithMessage("Start time must be supplied in UTC (use Z or +00:00).")
            .Must(value => value > DateTimeOffset.UtcNow)
            .When(request => request.StartsAtUtc.Offset == TimeSpan.Zero, ApplyConditionTo.CurrentValidator)
            .WithMessage("Start time must be in the future.");
    }
}
