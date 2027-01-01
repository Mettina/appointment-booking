using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Booking.Api.Models;
using Booking.Api.Services;
using Microsoft.AspNetCore.Authorization;

namespace Booking.Api.Endpoints;

public static class AppointmentEndpoints
{
    public static IEndpointRouteBuilder MapAppointmentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var appointments = endpoints.MapGroup("/api/appointments")
            .WithTags("Appointments")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Customer" });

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

        appointments.MapPost("", (
            BookAppointmentRequest request,
            ClaimsPrincipal principal,
            ProviderServiceStore services,
            WeeklyAvailabilityStore availability,
            BlockedPeriodStore blockedPeriods,
            AppointmentStore store) =>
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

            var service = services.GetForProvider(request.ProviderId, request.ServiceId);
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
            var timeZone = TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId);
            var localStart = TimeZoneInfo.ConvertTime(startsAtUtc, timeZone);
            var localEnd = TimeZoneInfo.ConvertTime(endsAtUtc, timeZone);
            var fitsWorkingHours = localStart.Date == localEnd.Date &&
                schedule.Windows.Any(window =>
                    Enum.TryParse<DayOfWeek>(window.Day, true, out var day) &&
                    day == localStart.DayOfWeek &&
                    TimeOnly.TryParseExact(window.StartTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var windowStart) &&
                    TimeOnly.TryParseExact(window.EndTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var windowEnd) &&
                    TimeOnly.FromDateTime(localStart.DateTime) >= windowStart &&
                    TimeOnly.FromDateTime(localEnd.DateTime) <= windowEnd);

            if (!fitsWorkingHours)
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
            return appointment is null
                ? Results.Conflict(new { message = "Requested time is no longer available." })
                : Results.Created($"/api/appointments/me", appointment);
        })
            .Produces<Appointment>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static bool TryGetCustomerId(ClaimsPrincipal principal, out Guid customerId) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out customerId);
}
