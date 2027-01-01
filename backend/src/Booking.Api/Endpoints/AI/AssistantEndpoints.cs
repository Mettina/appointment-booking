using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Booking.Api.Models.AI;
using Booking.Api.Services.AI;
using Microsoft.AspNetCore.Authorization;

namespace Booking.Api.Endpoints.AI;

public static class AssistantEndpoints
{
    public static IEndpointRouteBuilder MapAssistantEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var assistant = endpoints.MapGroup("/api/assistant")
            .WithTags("AI Assistant")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Customer" });

        assistant.MapPost("/search", (
            AssistantRequest request,
            ClaimsPrincipal principal,
            AssistantService service) =>
        {
            if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out _))
            {
                return Results.Unauthorized();
            }

            if (string.IsNullOrWhiteSpace(request.Message))
            {
                return Results.BadRequest(new { message = "A natural-language request is required." });
            }

            return Results.Ok(service.Search(request));
        })
            .WithSummary("Search services and available appointment slots")
            .WithDescription("The assistant uses current application data and never books an appointment. Booking requires a separate normal API request.")
            .Produces<AssistantResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        return endpoints;
    }
}
