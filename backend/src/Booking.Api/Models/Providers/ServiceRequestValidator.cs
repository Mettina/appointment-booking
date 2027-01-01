namespace Booking.Api.Models.Providers;

public static class ServiceRequestValidator
{
    public static Dictionary<string, string[]> Validate(ServiceRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            errors[nameof(request.Name)] = ["Name is required."];
        }
        else if (request.Name.Trim().Length > 100)
        {
            errors[nameof(request.Name)] = ["Name must be 100 characters or fewer."];
        }

        if (request.Description?.Length > 1000)
        {
            errors[nameof(request.Description)] = ["Description must be 1000 characters or fewer."];
        }

        if (request.DurationMinutes is < 1 or > 1440)
        {
            errors[nameof(request.DurationMinutes)] = ["Duration must be between 1 and 1440 minutes."];
        }

        if (request.Price < 0)
        {
            errors[nameof(request.Price)] = ["Price cannot be negative."];
        }

        return errors;
    }
}
