namespace Booking.Api.Models.Appointments;

public enum AppointmentStatus
{
    Pending,
    Confirmed,
    Cancelled,
    Rejected,
    Completed
}

public sealed record BookAppointmentRequest(
    Guid ProviderId,
    Guid ServiceId,
    DateTimeOffset StartsAtUtc);

public sealed record RescheduleAppointmentRequest(DateTimeOffset StartsAtUtc);

public sealed record Appointment(
    Guid Id,
    Guid CustomerId,
    Guid ProviderId,
    Guid ServiceId,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    AppointmentStatus Status,
    DateTimeOffset CreatedAtUtc);
