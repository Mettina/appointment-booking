using System.Globalization;

namespace Booking.Api.Models.Availability;

public static class WeeklyAvailabilityValidator
{
    public static Dictionary<string, string[]> Validate(WeeklyAvailabilityRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.TimeZoneId))
        {
            errors[nameof(request.TimeZoneId)] = ["Time zone ID is required."];
        }
        else
        {
            try
            {
                TimeZoneInfo.FindSystemTimeZoneById(request.TimeZoneId.Trim());
            }
            catch (TimeZoneNotFoundException)
            {
                errors[nameof(request.TimeZoneId)] = ["Time zone ID is not recognized by this server."];
            }
            catch (InvalidTimeZoneException)
            {
                errors[nameof(request.TimeZoneId)] = ["Time zone data is invalid on this server."];
            }
        }

        if (request.Windows is null)
        {
            errors[nameof(request.Windows)] = ["Windows is required; use an empty array for no working hours."];
            return errors;
        }

        var parsedWindows = new List<(DayOfWeek Day, TimeOnly Start, TimeOnly End)>();
        for (var index = 0; index < request.Windows.Length; index++)
        {
            var window = request.Windows[index];
            if (window is null)
            {
                AddWindowError(errors, index, "Window cannot be null.");
                continue;
            }

            if (!Enum.TryParse<DayOfWeek>(window.Day, true, out var day) ||
                !Enum.IsDefined(day) ||
                !string.Equals(day.ToString(), window.Day.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                AddWindowError(errors, index, "Day must be a weekday name such as Monday.");
                continue;
            }

            if (!TimeOnly.TryParseExact(window.StartTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
            {
                AddWindowError(errors, index, "StartTime must use 24-hour HH:mm format.");
                continue;
            }

            if (!TimeOnly.TryParseExact(window.EndTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
            {
                AddWindowError(errors, index, "EndTime must use 24-hour HH:mm format.");
                continue;
            }

            if (start >= end)
            {
                AddWindowError(errors, index, "EndTime must be later than StartTime on the same day.");
                continue;
            }

            parsedWindows.Add((day, start, end));
        }

        var orderedWindows = parsedWindows
            .OrderBy(window => window.Day)
            .ThenBy(window => window.Start)
            .ToArray();
        for (var index = 1; index < orderedWindows.Length; index++)
        {
            var previous = orderedWindows[index - 1];
            var current = orderedWindows[index];
            if (previous.Day == current.Day && current.Start < previous.End)
            {
                errors[nameof(request.Windows)] =
                    ["Working-hour windows on the same day cannot overlap."];
                break;
            }
        }

        return errors;
    }

    private static void AddWindowError(IDictionary<string, string[]> errors, int index, string message) =>
        errors[$"{nameof(WeeklyAvailabilityRequest.Windows)}[{index}]"] = [message];
}
