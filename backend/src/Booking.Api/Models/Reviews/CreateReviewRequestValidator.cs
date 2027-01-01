namespace Booking.Api.Models.Reviews;

public static class CreateReviewRequestValidator
{
    private const int MaximumCommentLength = 1000;

    public static Dictionary<string, string[]> Validate(CreateReviewRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.Rating is < 1 or > 5)
        {
            errors[nameof(request.Rating)] = ["Rating must be between 1 and 5."];
        }

        if (request.Comment?.Length > MaximumCommentLength)
        {
            errors[nameof(request.Comment)] = [$"Comment cannot exceed {MaximumCommentLength} characters."];
        }

        return errors;
    }
}
