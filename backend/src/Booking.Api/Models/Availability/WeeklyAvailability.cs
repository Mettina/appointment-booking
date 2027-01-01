namespace Booking.Api.Models.Availability;

public sealed record WeeklyAvailabilityRequest(
    string TimeZoneId,
    AvailabilityWindowRequest[] Windows);

public sealed record AvailabilityWindowRequest(
    string Day,
    string StartTime,
    string EndTime);

public sealed record WeeklyAvailability(
    Guid ProviderId,
    string TimeZoneId,
    AvailabilityWindow[] Windows);

public sealed record AvailabilityWindow(
    string Day,
    string StartTime,
    string EndTime);
