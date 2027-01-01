namespace Booking.Api.Services.Security;

public sealed record JwtOptions(string SigningKey, string Issuer, string Audience);
