namespace Booking.Api.Models.Providers;

/// <summary>Service offering listed by a provider.</summary>
public sealed record ProviderService(
    Guid Id,
    Guid ProviderId,
    Guid CategoryId,
    string CategoryName,
    string Name,
    string? Description,
    int DurationMinutes,
    decimal Price);

/// <summary>Request to create or update a provider service.</summary>
public sealed record ServiceRequest(
    Guid CategoryId,
    string Name,
    string? Description,
    int DurationMinutes,
    decimal Price);
