using Booking.Api.Models.Appointments;
using Booking.Api.Services.Appointments;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Booking.Application.Providers;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Booking.Api.Endpoints.Providers;

public static class ProviderServiceEndpoints
{
    public static IEndpointRouteBuilder MapProviderServiceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var services = endpoints.MapGroup("/api/providers/{providerId:guid}/services")
            .WithTags("Provider services")
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Provider" })
            .AddEndpointFilter(EnsureProviderOwnsRoute);

        services.MapGet("", async Task<Ok<IReadOnlyList<ProviderServiceResponse>>> (
            Guid providerId, IProviderServiceCatalog catalog, CancellationToken cancellationToken) =>
            TypedResults.Ok(await catalog.GetForProviderAsync(providerId, cancellationToken)))
            .WithSummary("List the authenticated provider's services")
            .WithDescription("Lists the current provider's services and assigned categories.")
            .Produces<IReadOnlyList<ProviderServiceResponse>>();

        services.MapGet("/{serviceId:guid}", async Task<Results<Ok<ProviderServiceResponse>, NotFound>> (
            Guid providerId, Guid serviceId, IProviderServiceCatalog catalog, CancellationToken cancellationToken) =>
        {
            var service = await catalog.GetForProviderAsync(providerId, serviceId, cancellationToken);
            return service is null ? TypedResults.NotFound() : TypedResults.Ok(service);
        })
            .WithName("GetProviderService")
            .WithSummary("Get a provider service")
            .WithDescription("Returns a service only when it belongs to the authenticated provider.")
            .Produces<ProviderServiceResponse>()
            .Produces(StatusCodes.Status404NotFound);

        services.MapPost("", async Task<Results<Created<ProviderServiceResponse>, Conflict<string>, ValidationProblem>> (
            Guid providerId,
            CreateOrUpdateProviderServiceRequest request,
            IValidator<CreateOrUpdateProviderServiceRequest> validator,
            IProviderServiceCatalog catalog,
            CancellationToken cancellationToken) =>
        {
            var validation = await validator.ValidateAsync(request, cancellationToken);
            if (!validation.IsValid)
                return TypedResults.ValidationProblem(validation.ToDictionary());

            var created = await catalog.CreateAsync(providerId, request, cancellationToken);
            if (created is null)
                return TypedResults.Conflict("The selected category no longer exists.");

            return TypedResults.Created($"/api/providers/{providerId}/services/{created.Id}", created);
        })
            .WithSummary("Create a provider service and assign its category")
            .WithDescription("Creates a provider-owned offering associated with an existing catalog category.")
            .Produces<ProviderServiceResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status409Conflict)
            .ProducesValidationProblem();

        services.MapPut("/{serviceId:guid}", async Task<Results<NoContent, NotFound, ValidationProblem>> (
            Guid providerId,
            Guid serviceId,
            CreateOrUpdateProviderServiceRequest request,
            IValidator<CreateOrUpdateProviderServiceRequest> validator,
            IProviderServiceCatalog catalog,
            CancellationToken cancellationToken) =>
        {
            var validation = await validator.ValidateAsync(request, cancellationToken);
            if (!validation.IsValid)
                return TypedResults.ValidationProblem(validation.ToDictionary());

            var updated = await catalog.UpdateAsync(providerId, serviceId, request, cancellationToken);
            return updated is null ? TypedResults.NotFound() : TypedResults.NoContent();
        })
            .WithSummary("Update a provider service and its category")
            .WithDescription("Replaces a service's details and category when it belongs to the authenticated provider.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();

        services.MapDelete("/{serviceId:guid}", async Task<Results<NoContent, NotFound, Conflict<string>>> (
            Guid providerId, Guid serviceId, IProviderServiceCatalog catalog,
            AppointmentStore appointments, CancellationToken cancellationToken) =>
        {
            var inUse = appointments.GetForProvider(providerId).Any(a =>
                a.ServiceId == serviceId &&
                a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed);
            if (inUse)
                return TypedResults.Conflict("This service has active appointments.");

            return await catalog.DeleteAsync(providerId, serviceId, cancellationToken)
                ? TypedResults.NoContent()
                : TypedResults.NotFound();
        })
            .WithSummary("Delete a provider service")
            .WithDescription("Deletes a service only when it belongs to the authenticated provider.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapGet("/api/services", async Task<Ok<IReadOnlyList<ProviderServiceResponse>>> (
            Guid? categoryId, IProviderServiceCatalog catalog, CancellationToken cancellationToken) =>
            TypedResults.Ok(await catalog.DiscoverAsync(categoryId, cancellationToken)))
            .RequireAuthorization(new AuthorizeAttribute { Roles = "Customer" })
            .WithTags("Service discovery")
            .WithName("DiscoverServices")
            .WithSummary("Browse services, optionally filtered by category")
            .WithDescription("Lists services or filters them by the supplied category ID.")
            .Produces<IReadOnlyList<ProviderServiceResponse>>();

        return endpoints;
    }

    private static async ValueTask<object?> EnsureProviderOwnsRoute(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var providerIdValue = context.HttpContext.Request.RouteValues["providerId"]?.ToString();
        var userIdValue = context.HttpContext.User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(providerIdValue, out var providerId) ||
            !Guid.TryParse(userIdValue, out var userId) ||
            providerId != userId)
            return Results.Forbid();

        return await next(context);
    }
}
