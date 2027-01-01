namespace Booking.Api.Models;

public sealed record AssistantRequest(string Message, DateTimeOffset? Date);

public sealed record AssistantSlot(
    Guid ProviderId,
    Guid ServiceId,
    string ServiceName,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc);

public sealed record AssistantResponse(
    string Message,
    ProviderService[] MatchingServices,
    AssistantSlot[] AvailableSlots);
