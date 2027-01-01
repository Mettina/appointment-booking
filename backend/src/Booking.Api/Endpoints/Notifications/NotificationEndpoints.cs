using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Booking.Api.Models.Notifications;
using Booking.Api.Services.Notifications;
using Microsoft.AspNetCore.Authorization;

namespace Booking.Api.Endpoints.Notifications;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var notifications = endpoints.MapGroup("/api/notifications")
            .WithTags("Notifications")
            .RequireAuthorization();

        notifications.MapGet("/me", (
            ClaimsPrincipal principal,
            NotificationStore store) =>
        {
            if (!TryGetUserId(principal, out var userId))
            {
                return Results.Unauthorized();
            }

            return Results.Ok(store.GetForUser(userId));
        })
            .Produces<AppNotification[]>()
            .Produces(StatusCodes.Status401Unauthorized);

        notifications.MapPost("/{notificationId:guid}/read", (
            Guid notificationId,
            ClaimsPrincipal principal,
            NotificationStore store) =>
        {
            if (!TryGetUserId(principal, out var userId))
            {
                return Results.Unauthorized();
            }

            var notification = store.MarkRead(userId, notificationId);
            return notification is null ? Results.NotFound() : Results.Ok(notification);
        })
            .Produces<AppNotification>()
            .Produces(StatusCodes.Status404NotFound);

        return endpoints;
    }

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out userId);
}
