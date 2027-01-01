namespace Booking.Api.Models.Availability;

public static class BlockedPeriodValidator
{
    public static Dictionary<string, string[]> Validate(BlockedPeriodRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.StartsAt >= request.EndsAt)
        {
            errors[nameof(request.EndsAt)] = ["End time must be later than start time."];
        }

        if (request.Reason?.Trim().Length > 250)
        {
            errors[nameof(request.Reason)] = ["Reason must be 250 characters or fewer."];
        }

        return errors;
    }
}
