namespace Booking.Api.Models.Availability;

public sealed record BlockedPeriodRequest(
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Reason);

public sealed record BlockedPeriod(
    Guid Id,
    Guid ProviderId,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    string? Reason);
