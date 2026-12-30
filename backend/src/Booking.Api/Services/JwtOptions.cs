namespace Booking.Api.Services;

public sealed record JwtOptions(string SigningKey, string Issuer, string Audience);
