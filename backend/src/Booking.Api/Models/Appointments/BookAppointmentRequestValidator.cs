namespace Booking.Api.Models.Appointments;

public static class BookAppointmentRequestValidator
{
    public static Dictionary<string, string[]> Validate(BookAppointmentRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.ProviderId == Guid.Empty)
        {
            errors[nameof(request.ProviderId)] = ["ProviderId is required."];
        }

        if (request.ServiceId == Guid.Empty)
        {
            errors[nameof(request.ServiceId)] = ["ServiceId is required."];
        }

        if (request.StartsAtUtc.Offset != TimeSpan.Zero)
        {
            errors[nameof(request.StartsAtUtc)] = ["Start time must be supplied in UTC (use Z or +00:00)."];
        }
        else if (request.StartsAtUtc <= DateTimeOffset.UtcNow)
        {
            errors[nameof(request.StartsAtUtc)] = ["Start time must be in the future."];
        }

        return errors;
    }
}
