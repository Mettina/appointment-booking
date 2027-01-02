using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Booking.Api.Models.Appointments;
using Booking.Api.Models.Audit;
using Booking.Api.Models.Availability;
using Booking.Api.Models.Providers;
using Booking.Api.Models.Reviews;
using Booking.Application.Providers;
using Booking.Api.Services.Appointments;
using Booking.Api.Services.Audit;
using Booking.Api.Services.Availability;
using Booking.Api.Services.Reviews;
using Booking.Api.Services.Notifications;
using Microsoft.AspNetCore.Authorization;

namespace Booking.Api.Endpoints.Appointments;

public static class AppointmentEndpoints
{
    public static IEndpointRouteBuilder MapAppointmentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var appointments = endpoints.MapGroup("/api/appointments")
            .WithTags("Appointments")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Customer" });

        var providerAppointments = endpoints.MapGroup("/api/providers/{providerId:guid}/appointments")
            .WithTags("Appointments")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Provider" })
            .AddEndpointFilter(async (context, next) =>
            {
                var providerIdValue = context.HttpContext.Request.RouteValues["providerId"]?.ToString();
                var userIdValue = context.HttpContext.User.FindFirstValue(JwtRegisteredClaimNames.Sub);
                if (!Guid.TryParse(providerIdValue, out var providerId) ||
                    !Guid.TryParse(userIdValue, out var userId) ||
                    providerId != userId)
                {
                    return Results.Forbid();
                }

                return await next(context);
            });

        providerAppointments.MapGet("", (Guid providerId, AppointmentStore store) =>
            Results.Ok(store.GetForProvider(providerId)))
            .WithSummary("List appointments for the authenticated provider")
            .Produces<Appointment[]>();

        providerAppointments.MapGet("/{appointmentId:guid}/history", (
            Guid providerId,
            Guid appointmentId,
            AppointmentStore appointmentStore,
            AppointmentAuditStore auditStore) =>
        {
            var appointment = appointmentStore.GetForProvider(providerId)
                .FirstOrDefault(item => item.Id == appointmentId);
            return appointment is null
                ? Results.NotFound()
                : Results.Ok(auditStore.GetForAppointment(appointmentId));
        })
            .WithSummary("Get an appointment's status history")
            .Produces<AppointmentAuditEntry[]>()
            .Produces(StatusCodes.Status404NotFound);

        providerAppointments.MapPost("/{appointmentId:guid}/confirm", (
            Guid providerId,
            Guid appointmentId,
            AppointmentStore store,
            NotificationDispatcher notifications) =>
        {
            var result = store.ConfirmForProvider(providerId, appointmentId, out var appointment);
            if (result == AppointmentUpdateResult.Updated && appointment is not null)
            {
                notifications.Add(
                    appointment.CustomerId,
                    appointment.Id,
                    "AppointmentConfirmed",
                    "Your appointment has been confirmed.");
            }
            return UpdateProviderAppointment(
                result,
                appointment,
                "Only pending appointments can be confirmed.");
        })
            .WithSummary("Confirm a pending appointment")
            .Produces<Appointment>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        providerAppointments.MapPost("/{appointmentId:guid}/reject", (
            Guid providerId,
            Guid appointmentId,
            AppointmentStore store,
            NotificationDispatcher notifications) =>
        {
            var result = store.RejectForProvider(providerId, appointmentId, out var appointment);
            if (result == AppointmentUpdateResult.Updated && appointment is not null)
            {
                notifications.Add(
                    appointment.CustomerId,
                    appointment.Id,
                    "AppointmentRejected",
                    "Your appointment has been rejected.");
            }
            return UpdateProviderAppointment(
                result,
                appointment,
                "Only pending appointments can be rejected.");
        })
            .WithSummary("Reject a pending appointment")
            .Produces<Appointment>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        providerAppointments.MapPost("/{appointmentId:guid}/complete", (
            Guid providerId,
            Guid appointmentId,
            AppointmentStore store,
            NotificationDispatcher notifications) =>
        {
            var result = store.CompleteForProvider(providerId, appointmentId, out var appointment);
            if (result == AppointmentUpdateResult.Updated && appointment is not null)
            {
                notifications.Add(
                    appointment.CustomerId,
                    appointment.Id,
                    "AppointmentCompleted",
                    "Your appointment has been completed. You can now leave a review.");
            }
            return UpdateProviderAppointment(
                result,
                appointment,
                "Only confirmed appointments that have ended can be completed.");
        })
            .WithSummary("Mark a confirmed appointment as completed")
            .Produces<Appointment>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        endpoints.MapGet("/api/providers/{providerId:guid}/reviews", (
            Guid providerId,
            ReviewStore store) =>
            Results.Ok(store.GetForProvider(providerId)))
            .AllowAnonymous()
            .WithTags("Reviews")
            .WithSummary("List a provider's customer reviews")
            .Produces<Review[]>();

        appointments.MapPut("/{appointmentId:guid}/reschedule", (
            Guid appointmentId,
            RescheduleAppointmentRequest request,
            ClaimsPrincipal principal,
            WeeklyAvailabilityStore availability,
            BlockedPeriodStore blockedPeriods,
            AppointmentStore store,
            NotificationDispatcher notifications) =>
        {
            var errors = RescheduleAppointmentRequestValidator.Validate(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            if (!TryGetCustomerId(principal, out var customerId))
            {
                return Results.Unauthorized();
            }

            var appointment = store.GetForCustomer(customerId, appointmentId);
            if (appointment is null)
            {
                return Results.NotFound();
            }

            var schedule = availability.GetForProvider(appointment.ProviderId);
            if (schedule is null)
            {
                return Results.Conflict(new { message = "Provider has not configured weekly availability." });
            }

            var duration = appointment.EndsAtUtc - appointment.StartsAtUtc;
            var endsAtUtc = request.StartsAtUtc.Add(duration);
            if (!FitsWorkingHours(schedule, request.StartsAtUtc, endsAtUtc))
            {
                return Results.Conflict(new { message = "Requested time is outside the provider's working hours." });
            }

            var conflictsWithBlockedPeriod = blockedPeriods.GetForProvider(appointment.ProviderId)
                .Any(period => request.StartsAtUtc < period.EndsAtUtc && endsAtUtc > period.StartsAtUtc);
            if (conflictsWithBlockedPeriod)
            {
                return Results.Conflict(new { message = "Requested time overlaps a provider blocked period." });
            }

            var result = store.TryRescheduleForCustomer(
                customerId,
                appointmentId,
                request.StartsAtUtc,
                endsAtUtc,
                out var updatedAppointment);
            if (result == AppointmentRescheduleResult.Updated && updatedAppointment is not null)
            {
                notifications.Add(
                    updatedAppointment.ProviderId,
                    updatedAppointment.Id,
                    "AppointmentRescheduled",
                    "A customer rescheduled an appointment.");
            }
            return result switch
            {
                AppointmentRescheduleResult.Updated => Results.Ok(updatedAppointment),
                AppointmentRescheduleResult.NotFound => Results.NotFound(),
                AppointmentRescheduleResult.InvalidStatus => Results.Conflict(new
                {
                    message = "Only pending or confirmed appointments can be rescheduled."
                }),
                AppointmentRescheduleResult.Conflict => Results.Conflict(new
                {
                    message = "Requested time is no longer available."
                }),
                _ => throw new InvalidOperationException("Unknown appointment reschedule result.")
            };
        })
            .WithSummary("Reschedule your pending or confirmed appointment")
            .WithDescription("The new start time must be in UTC. The provider's availability and blocked periods are checked again.")
            .Produces<Appointment>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        appointments.MapPost("/{appointmentId:guid}/reviews", (
            Guid appointmentId,
            CreateReviewRequest request,
            ClaimsPrincipal principal,
            AppointmentStore appointmentStore,
            ReviewStore reviewStore,
            NotificationDispatcher notifications) =>
        {
            var errors = CreateReviewRequestValidator.Validate(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            if (!TryGetCustomerId(principal, out var customerId))
            {
                return Results.Unauthorized();
            }

            var appointment = appointmentStore.GetForCustomer(customerId, appointmentId);
            if (appointment is null)
            {
                return Results.NotFound();
            }

            if (appointment.Status != AppointmentStatus.Completed)
            {
                return Results.Conflict(new
                {
                    message = "Only completed appointments can be reviewed."
                });
            }

            if (!reviewStore.TryAddForAppointment(appointment, request, out var review))
            {
                return Results.Conflict(new
                {
                    message = "This appointment has already been reviewed."
                });
            }

            notifications.Add(
                appointment.ProviderId,
                appointment.Id,
                "AppointmentReviewed",
                $"A customer left a {request.Rating}-star review.");

            return Results.Created($"/api/providers/{appointment.ProviderId}/reviews", review);
        })
            .WithSummary("Review a completed appointment")
            .Produces<Review>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        appointments.MapPost("/{appointmentId:guid}/cancel", (
            Guid appointmentId,
            ClaimsPrincipal principal,
            AppointmentStore store,
            NotificationDispatcher notifications) =>
        {
            if (!TryGetCustomerId(principal, out var customerId))
            {
                return Results.Unauthorized();
            }

            var result = store.CancelForCustomer(customerId, appointmentId, out var appointment);
            if (result == AppointmentUpdateResult.Updated && appointment is not null)
            {
                notifications.Add(
                    appointment.ProviderId,
                    appointment.Id,
                    "AppointmentCancelled",
                    "A customer cancelled an appointment.");
            }
            return result switch
            {
                AppointmentUpdateResult.Updated => Results.Ok(appointment),
                AppointmentUpdateResult.NotFound => Results.NotFound(),
                AppointmentUpdateResult.InvalidStatus => Results.Conflict(new
                {
                    message = "Only pending or confirmed appointments can be cancelled."
                }),
                _ => throw new InvalidOperationException("Unknown appointment update result.")
            };
        })
            .WithSummary("Cancel your pending or confirmed appointment")
            .Produces<Appointment>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        appointments.MapGet("/me", (ClaimsPrincipal principal, AppointmentStore store) =>
        {
            if (!TryGetCustomerId(principal, out var customerId))
            {
                return Results.Unauthorized();
            }

            return Results.Ok(store.GetForCustomer(customerId));
        })
            .Produces<Appointment[]>()
            .Produces(StatusCodes.Status401Unauthorized);

        appointments.MapGet("/{appointmentId:guid}", (
            Guid appointmentId,
            ClaimsPrincipal principal,
            AppointmentStore store) =>
        {
            if (!TryGetCustomerId(principal, out var customerId))
            {
                return Results.Unauthorized();
            }

            var appointment = store.GetForCustomer(customerId, appointmentId);
            return appointment is null ? Results.NotFound() : Results.Ok(appointment);
        })
            .Produces<Appointment>()
            .Produces(StatusCodes.Status404NotFound);

        appointments.MapGet("/{appointmentId:guid}/history", (
            Guid appointmentId,
            ClaimsPrincipal principal,
            AppointmentStore appointmentStore,
            AppointmentAuditStore auditStore) =>
        {
            if (!TryGetCustomerId(principal, out var customerId))
            {
                return Results.Unauthorized();
            }

            var appointment = appointmentStore.GetForCustomer(customerId, appointmentId);
            return appointment is null
                ? Results.NotFound()
                : Results.Ok(auditStore.GetForAppointment(appointmentId));
        })
            .WithSummary("Get your appointment's status history")
            .Produces<AppointmentAuditEntry[]>()
            .Produces(StatusCodes.Status404NotFound);

        appointments.MapPost("", async (
            BookAppointmentRequest request,
            ClaimsPrincipal principal,
            IProviderServiceCatalog services,
            WeeklyAvailabilityStore availability,
            BlockedPeriodStore blockedPeriods,
            AppointmentStore store,
            NotificationDispatcher notifications,
            CancellationToken cancellationToken) =>
        {
            var errors = BookAppointmentRequestValidator.Validate(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            if (!TryGetCustomerId(principal, out var customerId))
            {
                return Results.Unauthorized();
            }

            var service = await services.GetForProviderAsync(
                request.ProviderId,
                request.ServiceId,
                cancellationToken);
            if (service is null)
            {
                return Results.NotFound(new { message = "Provider service was not found." });
            }

            var schedule = availability.GetForProvider(request.ProviderId);
            if (schedule is null)
            {
                return Results.Conflict(new { message = "Provider has not configured weekly availability." });
            }

            var startsAtUtc = request.StartsAtUtc;
            var endsAtUtc = startsAtUtc.AddMinutes(service.DurationMinutes);
            if (!FitsWorkingHours(schedule, startsAtUtc, endsAtUtc))
            {
                return Results.Conflict(new { message = "Requested time is outside the provider's working hours." });
            }

            var conflictsWithBlockedPeriod = blockedPeriods.GetForProvider(request.ProviderId)
                .Any(period => startsAtUtc < period.EndsAtUtc && endsAtUtc > period.StartsAtUtc);
            if (conflictsWithBlockedPeriod)
            {
                return Results.Conflict(new { message = "Requested time overlaps a provider blocked period." });
            }

            var appointment = store.TryBook(
                customerId,
                request.ProviderId,
                request.ServiceId,
                startsAtUtc,
                endsAtUtc);
            if (appointment is null)
            {
                return Results.Conflict(new { message = "Requested time is no longer available." });
            }

            notifications.Add(
                appointment.ProviderId,
                appointment.Id,
                "AppointmentBooked",
                "A customer booked a new appointment.");
            notifications.Add(
                appointment.CustomerId,
                appointment.Id,
                "AppointmentBooked",
                "Your appointment request was submitted.");
            return Results.Created($"/api/appointments/me", appointment);
        })
            .Produces<Appointment>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);
        endpoints.MapGet("/api/providers/{providerId:guid}/services/{serviceId:guid}/slots", async (
Guid providerId,
Guid serviceId,
DateOnly date,
IProviderServiceCatalog services,
WeeklyAvailabilityStore availability,
BlockedPeriodStore blockedPeriods,
AppointmentStore store,
CancellationToken cancellationToken) =>
{
var service = await services.GetForProviderAsync(providerId, serviceId, cancellationToken);
if (service is null)
{
    return Results.NotFound(new { message = "Provider service was not found." });
}

var slots = new List<DateTimeOffset>();
var schedule = availability.GetForProvider(providerId);
if (schedule is null)
{
    return Results.Ok(slots);
}

var timeZone = TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId);
var duration = TimeSpan.FromMinutes(service.DurationMinutes);

    // Times that are already taken
var busy = store.GetForProvider(providerId)
    .Where(a => a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed)
    .Select(a => (Start: a.StartsAtUtc, End: a.EndsAtUtc))
    .Concat(blockedPeriods.GetForProvider(providerId)
        .Select(p => (Start: p.StartsAtUtc, End: p.EndsAtUtc)))
    .ToArray();

foreach (var window in schedule.Windows.Where(w => w.Day == date.DayOfWeek.ToString()))
{
    var open = TimeOnly.ParseExact(window.StartTime, "HH:mm", CultureInfo.InvariantCulture).ToTimeSpan();
    var close = TimeOnly.ParseExact(window.EndTime, "HH:mm", CultureInfo.InvariantCulture).ToTimeSpan();

    for (var time = open; time + duration <= close; time += TimeSpan.FromMinutes(30))
    {
        var local = date.ToDateTime(TimeOnly.FromTimeSpan(time));
        if (timeZone.IsInvalidTime(local))
        {
            continue;
        }

        var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, timeZone));
        var end = start + duration;

        if (start > DateTimeOffset.UtcNow && !busy.Any(b => start < b.End && end > b.Start))
        {
            slots.Add(start);
        }
    }
}

return Results.Ok(slots);
})
.RequireAuthorization(new AuthorizeAttribute { Roles = "Customer" })
.WithTags("Appointments")
.WithSummary("List free start times (UTC) for a service on one date")
.Produces<DateTimeOffset[]>()
.Produces(StatusCodes.Status404NotFound);

        return endpoints;
    }

    private static bool TryGetCustomerId(ClaimsPrincipal principal, out Guid customerId) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out customerId);

    private static bool FitsWorkingHours(
        WeeklyAvailability schedule,
        DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc)
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId);
        var localStart = TimeZoneInfo.ConvertTime(startsAtUtc, timeZone);
        var localEnd = TimeZoneInfo.ConvertTime(endsAtUtc, timeZone);
        return localStart.Date == localEnd.Date &&
            schedule.Windows.Any(window =>
                Enum.TryParse<DayOfWeek>(window.Day, true, out var day) &&
                day == localStart.DayOfWeek &&
                TimeOnly.TryParseExact(window.StartTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var windowStart) &&
                TimeOnly.TryParseExact(window.EndTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var windowEnd) &&
                TimeOnly.FromDateTime(localStart.DateTime) >= windowStart &&
                TimeOnly.FromDateTime(localEnd.DateTime) <= windowEnd);
    }

    private static IResult UpdateProviderAppointment(
        AppointmentUpdateResult result,
        Appointment? appointment,
        string invalidStatusMessage) =>
        result switch
        {
            AppointmentUpdateResult.Updated => Results.Ok(appointment),
            AppointmentUpdateResult.NotFound => Results.NotFound(),
            AppointmentUpdateResult.InvalidStatus => Results.Conflict(new { message = invalidStatusMessage }),
            _ => throw new InvalidOperationException("Unknown appointment update result.")
        };
}
