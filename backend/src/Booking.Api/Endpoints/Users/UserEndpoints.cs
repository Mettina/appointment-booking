using Microsoft.AspNetCore.Authorization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Booking.Api.Models.Authentication;
using Booking.Api.Models.Users;
using Booking.Api.Services.Authentication;

namespace Booking.Api.Endpoints.Users;

public static class UserEndpoints
{
    public static RouteGroupBuilder MapUserEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var users = endpoints.MapGroup("/api/users")
            .WithTags("Users")
            .RequireAuthorization();

        users.MapGet("/me", (ClaimsPrincipal principal, InMemoryUserStore store) =>
        {
            if (!TryGetUserId(principal, out var userId))
            {
                return Results.Unauthorized();
            }

            var user = store.FindById(userId);
            return user is null
                ? Results.Unauthorized()
                : Results.Ok(new AuthenticatedUser(user.Id, user.FullName, user.Email, user.Role));
        })
            .Produces<AuthenticatedUser>()
            .Produces(StatusCodes.Status401Unauthorized);

        users.MapPut("/me", (
            ProfileUpdateRequest request,
            ClaimsPrincipal principal,
            InMemoryUserStore store) =>
        {
            var errors = ProfileUpdateValidator.Validate(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            if (!TryGetUserId(principal, out var userId))
            {
                return Results.Unauthorized();
            }

            var user = store.UpdateFullName(userId, request.FullName);
            return user is null
                ? Results.Unauthorized()
                : Results.Ok(new AuthenticatedUser(user.Id, user.FullName, user.Email, user.Role));
        })
            .Produces<AuthenticatedUser>()
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        endpoints.MapGet("/api/providers", (InMemoryUserStore store) =>
   Results.Ok(store.GetAll()
       .Where(u => u.Role == "Provider" && u.IsActive && u.IsEmailVerified)
       .OrderBy(u => u.FullName)
       .Select(u => new { u.Id, u.FullName })))
       .RequireAuthorization(new AuthorizeAttribute { Roles = "Customer" })
       .WithTags("Service discovery")
       .WithSummary("List providers with their names");
        return users;
    }

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out userId);
}
