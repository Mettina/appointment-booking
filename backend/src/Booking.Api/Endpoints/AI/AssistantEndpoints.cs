using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Booking.Api.Models.AI;
using Booking.Api.Services.AI;
using Microsoft.AspNetCore.Authorization;
using System.Text.Json;

namespace Booking.Api.Endpoints.AI;

public static class AssistantEndpoints
{
    public static IEndpointRouteBuilder MapAssistantEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var assistant = endpoints.MapGroup("/api/assistant")
            .WithTags("AI Assistant")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Customer" });

        assistant.MapPost("/search", async (
            AssistantRequest request,
            ClaimsPrincipal principal,
            AssistantService service,
            OpenAiAssistantService openAi,
            ILogger<OpenAiAssistantService> logger,
            CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out _))
            {
                return Results.Unauthorized();
            }

            if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Length > 1000)
            {
                return Results.BadRequest(new
                {
                    message = "A natural-language request of 1000 characters or fewer is required."
                });
            }

            var searchResults = await service.SearchAsync(request, cancellationToken);
            if (!openAi.IsConfigured)
            {
                return Results.Ok(searchResults with
                {
                    Message = $"{searchResults.Message} OpenAI is not configured; these are local search results."
                });
            }

            try
            {
                var responseMessage = await openAi.GenerateMessageAsync(
                    request.Message,
                    searchResults,
                    cancellationToken);
                return Results.Ok(searchResults with
                {
                    Message = responseMessage,
                    AiPowered = true
                });
            }
            catch (HttpRequestException exception)
            {
                logger.LogError(exception, "The OpenAI assistant request failed.");
                return Results.Problem(
                    "The AI assistant is temporarily unavailable.",
                    statusCode: StatusCodes.Status502BadGateway);
            }
            catch (JsonException exception)
            {
                logger.LogError(exception, "The OpenAI assistant returned an invalid response.");
                return Results.Problem(
                    "The AI assistant returned an invalid response.",
                    statusCode: StatusCodes.Status502BadGateway);
            }
            catch (InvalidDataException exception)
            {
                logger.LogError(exception, "The OpenAI assistant returned an invalid response.");
                return Results.Problem(
                    "The AI assistant returned an invalid response.",
                    statusCode: StatusCodes.Status502BadGateway);
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(exception, "The OpenAI assistant request timed out.");
                return Results.Problem(
                    "The AI assistant request timed out.",
                    statusCode: StatusCodes.Status504GatewayTimeout);
            }
        })
            .WithSummary("Search services and available appointment slots")
            .WithDescription("The assistant uses current application data and never books an appointment. Booking requires a separate normal API request.")
            .Produces<AssistantResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status502BadGateway)
            .Produces(StatusCodes.Status504GatewayTimeout);

        return endpoints;
    }
}
