namespace Booking.Api.Models;

public sealed record AppointmentAuditEntry(
    Guid Id,
    Guid AppointmentId,
    Guid ActorUserId,
    string Action,
    AppointmentStatus? PreviousStatus,
    AppointmentStatus? NewStatus,
    DateTimeOffset? PreviousStartsAtUtc,
    DateTimeOffset? NewStartsAtUtc,
    DateTimeOffset CreatedAtUtc);
