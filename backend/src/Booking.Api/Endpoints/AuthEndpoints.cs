using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Booking.Api.Models;
using Booking.Api.Services;
using Microsoft.AspNetCore.Identity;

namespace Booking.Api.Endpoints;

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/api/auth").WithTags("Authentication");

        auth.MapPost("/register", (
            RegisterRequest request,
            InMemoryUserStore users) =>
        {
            var errors = AuthRequestValidator.ValidateRegistration(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var user = users.Create(request);
            if (user is null)
            {
                return Results.Conflict(new { message = "An account with this email already exists." });
            }

            return Results.Json(
                new AuthenticatedUser(user.Id, user.FullName, user.Email, user.Role),
                statusCode: StatusCodes.Status201Created);
        })
            .Produces<AuthenticatedUser>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status409Conflict);

        auth.MapPost("/login", (
            LoginRequest request,
            InMemoryUserStore users,
            JwtTokenService tokens) =>
        {
            var errors = AuthRequestValidator.ValidateLogin(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var user = users.FindByEmail(request.Email);
            if (user is null || !users.VerifyPassword(user, request.Password))
            {
                return Results.Unauthorized();
            }

            return Results.Ok(tokens.CreateToken(user));
        })
            .Produces<LoginResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        auth.MapPost("/refresh", (
            RefreshTokenRequest request,
            InMemoryRefreshTokenStore refreshTokens,
            InMemoryUserStore users,
            JwtTokenService tokens) =>
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken) || request.RefreshToken.Length > 512)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    [nameof(request.RefreshToken)] = ["A refresh token of 512 characters or fewer is required."]
                });
            }

            if (!refreshTokens.TryConsume(request.RefreshToken, out var userId))
            {
                return Results.Unauthorized();
            }

            var user = users.FindById(userId);
            return user is null
                ? Results.Unauthorized()
                : Results.Ok(tokens.CreateToken(user));
        })
            .Produces<LoginResponse>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        auth.MapPost("/logout", (
            RefreshTokenRequest request,
            ClaimsPrincipal principal,
            InMemoryRefreshTokenStore refreshTokens) =>
        {
            var idValue = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            if (!Guid.TryParse(idValue, out var userId) ||
                !refreshTokens.RevokeForUser(request.RefreshToken, userId))
            {
                return Results.Unauthorized();
            }

            return Results.NoContent();
        })
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized);

        auth.MapGet("/me", (ClaimsPrincipal principal) =>
        {
            var idValue = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            if (!Guid.TryParse(idValue, out var id))
            {
                return Results.Unauthorized();
            }

            var fullName = principal.FindFirstValue(JwtRegisteredClaimNames.Name);
            var email = principal.FindFirstValue(JwtRegisteredClaimNames.Email);
            var role = principal.FindFirstValue("role");
            if (string.IsNullOrWhiteSpace(fullName) ||
                string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(role))
            {
                return Results.Unauthorized();
            }

            return Results.Ok(new AuthenticatedUser(id, fullName, email, role));
        })
            .RequireAuthorization()
            .Produces<AuthenticatedUser>()
            .Produces(StatusCodes.Status401Unauthorized);

        return auth;
    }
}
