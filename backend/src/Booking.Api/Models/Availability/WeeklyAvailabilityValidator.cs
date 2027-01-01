using System.Globalization;
using FluentValidation;

namespace Booking.Api.Models.Availability;

public static class WeeklyAvailabilityValidator
{
    public static IDictionary<string, string[]> Validate(WeeklyAvailabilityRequest request) =>
        new WeeklyAvailabilityFluentValidator().Validate(request).ToDictionary();
}

public sealed class WeeklyAvailabilityFluentValidator : AbstractValidator<WeeklyAvailabilityRequest>
{
    public WeeklyAvailabilityFluentValidator()
    {
        RuleFor(request => request).Custom(ValidateSchedule);
    }

    private static void ValidateSchedule(WeeklyAvailabilityRequest request, ValidationContext<WeeklyAvailabilityRequest> context)
    {
        if (string.IsNullOrWhiteSpace(request.TimeZoneId))
        {
            context.AddFailure(nameof(request.TimeZoneId), "Time zone ID is required.");
        }
        else
        {
            try
            {
                TimeZoneInfo.FindSystemTimeZoneById(request.TimeZoneId.Trim());
            }
            catch (TimeZoneNotFoundException)
            {
                context.AddFailure(nameof(request.TimeZoneId), "Time zone ID is not recognized by this server.");
            }
            catch (InvalidTimeZoneException)
            {
                context.AddFailure(nameof(request.TimeZoneId), "Time zone data is invalid on this server.");
            }
        }

        if (request.Windows is null)
        {
            context.AddFailure(nameof(request.Windows), "Windows is required; use an empty array for no working hours.");
            return;
        }

        var parsedWindows = new List<(DayOfWeek Day, TimeOnly Start, TimeOnly End)>();
        for (var index = 0; index < request.Windows.Length; index++)
        {
            var window = request.Windows[index];
            if (window is null)
            {
                AddWindowFailure(context, index, "Window cannot be null.");
                continue;
            }

            if (!Enum.TryParse<DayOfWeek>(window.Day, true, out var day) ||
                !Enum.IsDefined(day) ||
                !string.Equals(day.ToString(), window.Day.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                AddWindowFailure(context, index, "Day must be a weekday name such as Monday.");
                continue;
            }

            if (!TimeOnly.TryParseExact(window.StartTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
            {
                AddWindowFailure(context, index, "StartTime must use 24-hour HH:mm format.");
                continue;
            }

            if (!TimeOnly.TryParseExact(window.EndTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
            {
                AddWindowFailure(context, index, "EndTime must use 24-hour HH:mm format.");
                continue;
            }

            if (start >= end)
            {
                AddWindowFailure(context, index, "EndTime must be later than StartTime on the same day.");
                continue;
            }

            parsedWindows.Add((day, start, end));
        }

        var orderedWindows = parsedWindows.OrderBy(window => window.Day).ThenBy(window => window.Start).ToArray();
        for (var index = 1; index < orderedWindows.Length; index++)
        {
            var previous = orderedWindows[index - 1];
            var current = orderedWindows[index];
            if (previous.Day == current.Day && current.Start < previous.End)
            {
                context.AddFailure(nameof(request.Windows), "Working-hour windows on the same day cannot overlap.");
                break;
            }
        }
    }

    private static void AddWindowFailure(
        ValidationContext<WeeklyAvailabilityRequest> context,
        int index,
        string message) =>
        context.AddFailure($"{nameof(WeeklyAvailabilityRequest.Windows)}[{index}]", message);
}
