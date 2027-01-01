namespace Booking.Api.Models.Providers;

public sealed record ProviderService(
    Guid Id,
    Guid ProviderId,
    string Name,
    string? Description,
    int DurationMinutes,
    decimal Price);

public sealed record ServiceRequest(
    string Name,
    string? Description,
    int DurationMinutes,
    decimal Price);
