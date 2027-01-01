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

        return users;
    }

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out userId);
}
