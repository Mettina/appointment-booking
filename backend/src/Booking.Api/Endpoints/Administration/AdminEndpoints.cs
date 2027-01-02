using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Booking.Api.Models.Authentication;
using Booking.Api.Services.Authentication;
using Booking.Api.Services.RefreshTokens;
using Microsoft.AspNetCore.Authorization;

namespace Booking.Api.Endpoints.Administration;

public sealed record UpdateUserStatusRequest(bool IsActive);

public sealed record UpdateUserRoleRequest(string Role);

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/admin")
            .WithTags("Administration")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" });

        admin.MapGet("/users", (InMemoryUserStore users) =>
            Results.Ok(users.GetAll().Select(user => new
            {
                user.Id,
                user.FullName,
                user.Email,
                user.Role,
                user.IsEmailVerified,
                user.IsActive
            }).ToArray()))
            .Produces(StatusCodes.Status200OK);

        admin.MapPut("/users/{userId:guid}/status", (
            Guid userId,
            UpdateUserStatusRequest request,
            ClaimsPrincipal principal,
            InMemoryUserStore users,
            InMemoryRefreshTokenStore refreshTokens) =>
        {
            Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var actorId);
            if (actorId == userId)
            {
                return Results.Conflict(new { message = "An administrator cannot deactivate their own account." });
            }

            var user = users.UpdateActiveStatus(userId, request.IsActive);
            if (user is not null && !user.IsActive)
            {
                refreshTokens.RevokeAllForUser(userId);
            }
            return user is null
                ? Results.NotFound()
                : Results.Ok(new
                {
                    user.Id,
                    user.FullName,
                    user.Email,
                    user.Role,
                    user.IsEmailVerified,
                    user.IsActive
                });
        })
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        admin.MapPut("/users/{userId:guid}/role", (
            Guid userId,
            UpdateUserRoleRequest request,
            ClaimsPrincipal principal,
            InMemoryUserStore users) =>
        {
            if (request.Role is not ("Customer" or "Provider" or "Admin"))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    [nameof(request.Role)] = ["Role must be Customer, Provider, or Admin."]
                });
            }

            Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var actorId);
            if (actorId == userId)
            {
                return Results.Conflict(new { message = "An administrator cannot change their own role." });
            }

            var user = users.SetRole(userId, request.Role);
            return user is null
                ? Results.NotFound()
                : Results.Ok(new
                {
                    user.Id,
                    user.FullName,
                    user.Email,
                    user.Role,
                    user.IsEmailVerified,
                    user.IsActive
                });
        })
            .Produces(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status404NotFound);

        return endpoints;
    }
}
