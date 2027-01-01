using Booking.Api.Models.Appointments;
using Booking.Api.Models.Audit;

namespace Booking.Api.Services.Audit;

public sealed class AppointmentAuditStore
{
    private readonly object _lock = new();
    private readonly Dictionary<Guid, List<AppointmentAuditEntry>> _entriesByAppointment = [];

    public AppointmentAuditEntry[] GetForAppointment(Guid appointmentId)
    {
        lock (_lock)
        {
            if (!_entriesByAppointment.TryGetValue(appointmentId, out var entries))
            {
                return [];
            }

            return entries
                .OrderBy(entry => entry.CreatedAtUtc)
                .ToArray();
        }
    }

    public AppointmentAuditEntry Add(
        Guid appointmentId,
        Guid actorUserId,
        string action,
        AppointmentStatus? previousStatus,
        AppointmentStatus? newStatus,
        DateTimeOffset? previousStartsAtUtc,
        DateTimeOffset? newStartsAtUtc)
    {
        var entry = new AppointmentAuditEntry(
            Guid.NewGuid(),
            appointmentId,
            actorUserId,
            action,
            previousStatus,
            newStatus,
            previousStartsAtUtc,
            newStartsAtUtc,
            DateTimeOffset.UtcNow);

        lock (_lock)
        {
            if (!_entriesByAppointment.TryGetValue(appointmentId, out var entries))
            {
                entries = [];
                _entriesByAppointment[appointmentId] = entries;
            }

            entries.Add(entry);
        }

        return entry;
    }
}
