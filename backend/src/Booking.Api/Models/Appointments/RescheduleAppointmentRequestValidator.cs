namespace Booking.Api.Models.Appointments;

public static class RescheduleAppointmentRequestValidator
{
    public static Dictionary<string, string[]> Validate(RescheduleAppointmentRequest request)
    {
        var errors = new Dictionary<string, string[]>();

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
