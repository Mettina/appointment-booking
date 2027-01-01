using Booking.Api.Models.Appointments;

namespace Booking.Api.Models.Audit;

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
