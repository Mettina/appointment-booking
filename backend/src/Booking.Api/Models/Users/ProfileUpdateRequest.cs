namespace Booking.Api.Models.Users;

public sealed record ProfileUpdateRequest(string FullName);

public static class ProfileUpdateValidator
{
    public static Dictionary<string, string[]> Validate(ProfileUpdateRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.FullName))
        {
            return new Dictionary<string, string[]>
            {
                [nameof(request.FullName)] = ["Full name is required."]
            };
        }

        if (request.FullName.Trim().Length > 120)
        {
            return new Dictionary<string, string[]>
            {
                [nameof(request.FullName)] = ["Full name must be 120 characters or fewer."]
            };
        }

        return [];
    }
}
