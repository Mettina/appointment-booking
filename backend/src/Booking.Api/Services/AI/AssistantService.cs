using System.Globalization;
using Booking.Api.Models.AI;
using Booking.Api.Models.Appointments;
using Booking.Api.Models.Providers;
using Booking.Application.Providers;
using Booking.Api.Services.Appointments;
using Booking.Api.Services.Availability;

namespace Booking.Api.Services.AI;

public sealed class AssistantService(
    IProviderServiceCatalog services,
    WeeklyAvailabilityStore availability,
    BlockedPeriodStore blockedPeriods,
    AppointmentStore appointments)
{
    public async Task<AssistantResponse> SearchAsync(
        AssistantRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            return new AssistantResponse(
                "Tell me the service you need and an optional date.",
                [],
                []);
        }

        var allServices = (await services.GetAllServicesAsync(cancellationToken))
            .Select(service => new ProviderService(
                service.Id,
                service.ProviderId,
                service.CategoryId,
                service.CategoryName,
                service.Name,
                service.Description,
                service.DurationMinutes,
                service.Price))
            .ToArray();
        var ignored = new[] { "the", "and", "for", "need", "want", "with", "book", "please", "today", "tomorrow" };
        var words = request.Message
            .Split([' ', ',', '.', '?', '!'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(word => word.Trim('"').ToLowerInvariant())
            .Where(word => word.Length >= 3 && !ignored.Contains(word))
            .ToArray();

        var matchingServices = allServices
            .Where(service =>
                words.Any(word =>
                    service.Name.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                    (service.Description?.Contains(word, StringComparison.OrdinalIgnoreCase) ?? false)))
            .Take(10)
            .ToArray();

        if (matchingServices.Length == 0)
        {
            matchingServices = allServices.Take(10).ToArray();
        }

        var zoneId = matchingServices
            .Select(service => availability.GetForProvider(service.ProviderId)?.TimeZoneId)
            .FirstOrDefault(id => id is not null);
        var zone = zoneId is null ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var targetDate = ResolveDate(request, zone);
        var slots = FindSlots(matchingServices, targetDate);

        var message = targetDate is null
            ? slots.Length == 0
                ? $"I found {matchingServices.Length} possible service(s), but no upcoming slot could be listed."
                : $"I found {matchingServices.Length} possible service(s) and {slots.Length} available slot(s)."
            : slots.Length == 0
                ? $"I could not find an available slot on {targetDate:yyyy-MM-dd}."
                : $"I found {slots.Length} available slot(s) on {targetDate:yyyy-MM-dd}.";

        return new AssistantResponse(message, matchingServices, slots);
    }

    private AssistantSlot[] FindSlots(ProviderService[] matchingServices, DateOnly? targetDate)
    {
        var result = new List<AssistantSlot>();
        var todayUtc = DateTimeOffset.UtcNow;

        foreach (var service in matchingServices)
        {
            var schedule = availability.GetForProvider(service.ProviderId);
            if (schedule is null)
            {
                continue;
            }

            TimeZoneInfo timeZone;
            try
            {
                timeZone = TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId);
            }
            catch (TimeZoneNotFoundException)
            {
                continue;
            }

            var localToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(todayUtc, timeZone).Date);
            var dates = targetDate is not null
                ? new[] { targetDate.Value }
                : Enumerable.Range(0, 14).Select(offset => localToday.AddDays(offset)).ToArray();

            foreach (var date in dates)
            {
                foreach (var window in schedule.Windows)
                {
                    if (!Enum.TryParse<DayOfWeek>(window.Day, true, out var day) ||
                        day != date.DayOfWeek ||
                        !TimeOnly.TryParseExact(window.StartTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
                        !TimeOnly.TryParseExact(window.EndTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
                    {
                        continue;
                    }

                    var cursor = new TimeOnly(start.Hour, start.Minute);
                    while (cursor.AddMinutes(service.DurationMinutes) <= end)
                    {
                        var localStart = new DateTime(
                            date.Year,
                            date.Month,
                            date.Day,
                            cursor.Hour,
                            cursor.Minute,
                            0,
                            DateTimeKind.Unspecified);
                        var utcStart = TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone);
                        var startsAtUtc = new DateTimeOffset(utcStart, TimeSpan.Zero);
                        var endsAtUtc = startsAtUtc.AddMinutes(service.DurationMinutes);

                        if (startsAtUtc <= todayUtc)
                        {
                            cursor = cursor.AddMinutes(30);
                            continue;
                        }

                        var blocked = blockedPeriods.GetAll().Any(period =>
                            period.ProviderId == service.ProviderId &&
                            startsAtUtc < period.EndsAtUtc &&
                            endsAtUtc > period.StartsAtUtc);
                        var occupied = appointments.GetForProvider(service.ProviderId).Any(appointment =>
                            appointment.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed &&
                            startsAtUtc < appointment.EndsAtUtc &&
                            endsAtUtc > appointment.StartsAtUtc);

                        if (!blocked && !occupied)
                        {
                            result.Add(new AssistantSlot(
                                service.ProviderId,
                                service.Id,
                                service.Name,
                                startsAtUtc,
                                endsAtUtc));
                            if (result.Count >= 20)
                            {
                                return result.ToArray();
                            }
                        }

                        cursor = cursor.AddMinutes(30);
                    }
                }
            }
        }

        return result.ToArray();
    }

    private static DateOnly? ResolveDate(AssistantRequest request, TimeZoneInfo zone)
    {
        if (request.Date is not null)
        {
            return DateOnly.FromDateTime(request.Date.Value.Date);
        }

        var localNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime;
        var message = request.Message.ToLowerInvariant();
        if (message.Contains("tomorrow"))
        {
            return DateOnly.FromDateTime(localNow.AddDays(1));
        }
        if (message.Contains("today"))
        {
            return DateOnly.FromDateTime(localNow);
        }

        var match = System.Text.RegularExpressions.Regex.Match(
            request.Message,
            @"\b(?<date>\d{4}-\d{2}-\d{2})\b");
        return match.Success &&
            DateOnly.TryParseExact(match.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : null;
    }
}
