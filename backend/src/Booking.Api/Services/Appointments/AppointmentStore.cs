using Booking.Api.Models.Appointments;
using Booking.Api.Models.Audit;
using Booking.Api.Services.Audit;

namespace Booking.Api.Services.Appointments;

public sealed class AppointmentStore
{
    private readonly object _lock = new();
    private readonly Dictionary<Guid, Appointment> _appointments = [];
    private readonly AppointmentAuditStore _auditStore;

    public AppointmentStore(AppointmentAuditStore auditStore)
    {
        _auditStore = auditStore;
    }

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

    public Appointment[] GetForProvider(Guid providerId)
    {
        lock (_lock)
        {
            return _appointments.Values
                .Where(appointment => appointment.ProviderId == providerId)
                .OrderBy(appointment => appointment.StartsAtUtc)
                .ToArray();
        }
    }

    public AppointmentUpdateResult ConfirmForProvider(
        Guid providerId,
        Guid appointmentId,
        out Appointment? updatedAppointment) =>
        UpdateStatus(
            appointmentId,
            providerId,
            isProvider: true,
            AppointmentStatus.Confirmed,
            [AppointmentStatus.Pending],
            out updatedAppointment);

    public AppointmentUpdateResult RejectForProvider(
        Guid providerId,
        Guid appointmentId,
        out Appointment? updatedAppointment) =>
        UpdateStatus(
            appointmentId,
            providerId,
            isProvider: true,
            AppointmentStatus.Rejected,
            [AppointmentStatus.Pending],
            out updatedAppointment);

    public AppointmentUpdateResult CompleteForProvider(
        Guid providerId,
        Guid appointmentId,
        out Appointment? updatedAppointment) =>
        UpdateStatus(
            appointmentId,
            providerId,
            isProvider: true,
            AppointmentStatus.Completed,
            [AppointmentStatus.Confirmed],
            out updatedAppointment);

    public AppointmentUpdateResult CancelForCustomer(
        Guid customerId,
        Guid appointmentId,
        out Appointment? updatedAppointment) =>
        UpdateStatus(
            appointmentId,
            customerId,
            isProvider: false,
            AppointmentStatus.Cancelled,
            [AppointmentStatus.Pending, AppointmentStatus.Confirmed],
            out updatedAppointment);

    public AppointmentRescheduleResult TryRescheduleForCustomer(
        Guid customerId,
        Guid appointmentId,
        DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc,
        out Appointment? updatedAppointment)
    {
        lock (_lock)
        {
            if (!_appointments.TryGetValue(appointmentId, out var appointment) ||
                appointment.CustomerId != customerId)
            {
                updatedAppointment = null;
                return AppointmentRescheduleResult.NotFound;
            }

            if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
            {
                updatedAppointment = null;
                return AppointmentRescheduleResult.InvalidStatus;
            }

            var overlaps = _appointments.Values.Any(existing =>
                existing.Id != appointmentId &&
                existing.ProviderId == appointment.ProviderId &&
                existing.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed &&
                startsAtUtc < existing.EndsAtUtc &&
                endsAtUtc > existing.StartsAtUtc);
            if (overlaps)
            {
                updatedAppointment = null;
                return AppointmentRescheduleResult.Conflict;
            }

            updatedAppointment = appointment with
            {
                StartsAtUtc = startsAtUtc,
                EndsAtUtc = endsAtUtc,
                Status = AppointmentStatus.Pending
            };
            _appointments[appointmentId] = updatedAppointment;
            _auditStore.Add(
                appointmentId,
                customerId,
                "Rescheduled",
                appointment.Status,
                AppointmentStatus.Pending,
                appointment.StartsAtUtc,
                startsAtUtc);
            return AppointmentRescheduleResult.Updated;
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
            // Keep conflict detection and insertion atomic so concurrent bookings cannot overlap.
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
            _auditStore.Add(
                appointment.Id,
                customerId,
                "Booked",
                null,
                AppointmentStatus.Pending,
                null,
                appointment.StartsAtUtc);
            return appointment;
        }
    }

    private AppointmentUpdateResult UpdateStatus(
        Guid appointmentId,
        Guid ownerId,
        bool isProvider,
        AppointmentStatus newStatus,
        AppointmentStatus[] allowedCurrentStatuses,
        out Appointment? updatedAppointment)
    {
        lock (_lock)
        {
            // Check ownership and allowed status in the same critical section as the update.
            if (!_appointments.TryGetValue(appointmentId, out var appointment) ||
                (isProvider ? appointment.ProviderId : appointment.CustomerId) != ownerId)
            {
                updatedAppointment = null;
                return AppointmentUpdateResult.NotFound;
            }
                if (!allowedCurrentStatuses.Contains(appointment.Status) ||
                (newStatus == AppointmentStatus.Completed && appointment.EndsAtUtc > DateTimeOffset.UtcNow))
            {
                updatedAppointment = null;
                return AppointmentUpdateResult.InvalidStatus;
            }

            updatedAppointment = appointment with { Status = newStatus };
            _appointments[appointmentId] = updatedAppointment;
            _auditStore.Add(
                appointmentId,
                ownerId,
                newStatus switch
                {
                    AppointmentStatus.Confirmed => "Confirmed",
                    AppointmentStatus.Rejected => "Rejected",
                    AppointmentStatus.Cancelled => "Cancelled",
                    AppointmentStatus.Completed => "Completed",
                    _ => "StatusChanged"
                },
                appointment.Status,
                newStatus,
                appointment.StartsAtUtc,
                appointment.StartsAtUtc);
            return AppointmentUpdateResult.Updated;
        }
    }
}

public enum AppointmentUpdateResult
{
    Updated,
    NotFound,
    InvalidStatus
}

public enum AppointmentRescheduleResult
{
    Updated,
    NotFound,
    InvalidStatus,
    Conflict
}
