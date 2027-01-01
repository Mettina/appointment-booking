using Booking.Api.Models.Availability;

namespace Booking.Api.Services.Availability;

public sealed class WeeklyAvailabilityStore
{
    private readonly object _lock = new();
    private readonly Dictionary<Guid, WeeklyAvailability> _schedules = [];

    public WeeklyAvailability[] GetAll()
    {
        lock (_lock)
        {
            return _schedules.Values
                .OrderBy(schedule => schedule.ProviderId)
                .ToArray();
        }
    }

    public WeeklyAvailability? GetForProvider(Guid providerId)
    {
        lock (_lock)
        {
            return _schedules.GetValueOrDefault(providerId);
        }
    }

    public WeeklyAvailability SetForProvider(Guid providerId, WeeklyAvailabilityRequest request)
    {
        var schedule = new WeeklyAvailability(
            providerId,
            request.TimeZoneId.Trim(),
            request.Windows
                .Select(window => new AvailabilityWindow(
                    Enum.Parse<DayOfWeek>(window.Day, true).ToString(),
                    window.StartTime,
                    window.EndTime))
                .OrderBy(window => Enum.Parse<DayOfWeek>(window.Day))
                .ThenBy(window => window.StartTime, StringComparer.Ordinal)
                .ToArray());

        lock (_lock)
        {
            _schedules[providerId] = schedule;
        }

        return schedule;
    }
}
