using Booking.Api.Models;

namespace Booking.Api.Services;

public sealed class AppointmentStore
{
    private readonly object _lock = new();
    private readonly Dictionary<Guid, Appointment> _appointments = [];

    public Appointment[] GetForCustomer(Guid customerId)
    {
        lock (_lock)
        {
            return _appointments.Values
                .Where(appointment => appointment.CustomerId == customerId)
                .OrderBy(appointment => appointment.StartsAtUtc)
                .ToArray();
        }
    }

    public Appointment? GetForCustomer(Guid customerId, Guid appointmentId)
    {
        lock (_lock)
        {
            return _appointments.TryGetValue(appointmentId, out var appointment) &&
                appointment.CustomerId == customerId
                    ? appointment
                    : null;
        }
    }

    public Appointment? TryBook(
        Guid customerId,
        Guid providerId,
        Guid serviceId,
        DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc)
    {
        lock (_lock)
        {
            var overlaps = _appointments.Values.Any(appointment =>
                appointment.ProviderId == providerId &&
                appointment.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed &&
                startsAtUtc < appointment.EndsAtUtc &&
                endsAtUtc > appointment.StartsAtUtc);

            if (overlaps)
            {
                return null;
            }

            var appointment = new Appointment(
                Guid.NewGuid(),
                customerId,
                providerId,
                serviceId,
                startsAtUtc,
                endsAtUtc,
                AppointmentStatus.Pending,
                DateTimeOffset.UtcNow);
            _appointments.Add(appointment.Id, appointment);
            return appointment;
        }
    }
}
