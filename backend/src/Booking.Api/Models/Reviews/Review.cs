namespace Booking.Api.Models.Reviews;

public sealed record CreateReviewRequest(int Rating, string? Comment);

public sealed record Review(
    Guid Id,
    Guid AppointmentId,
    Guid ProviderId,
    int Rating,
    string? Comment,
    DateTimeOffset CreatedAtUtc);
