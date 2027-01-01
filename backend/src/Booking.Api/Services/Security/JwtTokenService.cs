using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Booking.Api.Models.Authentication;
using Booking.Api.Services.Authentication;
using Booking.Api.Services.RefreshTokens;
using Microsoft.IdentityModel.Tokens;

namespace Booking.Api.Services.Security;

public sealed class JwtTokenService(JwtOptions options, InMemoryRefreshTokenStore refreshTokens)
{
    public LoginResponse CreateToken(UserAccount user)
    {
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(30);
        var refreshToken = refreshTokens.Issue(user.Id);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Name, user.FullName),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim("role", user.Role)
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            options.Issuer,
            options.Audience,
            claims,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);
        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);

        return new LoginResponse(
            accessToken,
            "Bearer",
            expiresAt,
            refreshToken.Token,
            refreshToken.ExpiresAtUtc,
            new AuthenticatedUser(user.Id, user.FullName, user.Email, user.Role));
    }
}
