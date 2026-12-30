using Booking.Api.Models;
using Booking.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSingleton<ProviderServiceStore>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/", () => "Appointment Booking API");

var services = app.MapGroup("/api/providers/{providerId:guid}/services")
    .WithTags("Provider services");

services.MapGet("", (Guid providerId, ProviderServiceStore store) =>
    Results.Ok(store.GetForProvider(providerId)))
    .Produces<ProviderService[]>();

services.MapGet("/{serviceId:guid}", (Guid providerId, Guid serviceId, ProviderServiceStore store) =>
{
    var service = store.GetForProvider(providerId, serviceId);
    return service is null ? Results.NotFound() : Results.Ok(service);
})
    .WithName("GetProviderService")
    .Produces<ProviderService>()
    .Produces(StatusCodes.Status404NotFound);

services.MapPost("", (Guid providerId, ServiceRequest request, ProviderServiceStore store) =>
{
    var errors = ServiceRequestValidator.Validate(request);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    var service = store.Add(providerId, request);
    return Results.Created($"/api/providers/{providerId}/services/{service.Id}", service);
})
    .Produces<ProviderService>(StatusCodes.Status201Created)
    .ProducesValidationProblem();

services.MapPut("/{serviceId:guid}", (Guid providerId, Guid serviceId, ServiceRequest request, ProviderServiceStore store) =>
{
    var errors = ServiceRequestValidator.Validate(request);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    return store.Update(providerId, serviceId, request)
        ? Results.NoContent()
        : Results.NotFound();
})
    .Produces(StatusCodes.Status204NoContent)
    .Produces(StatusCodes.Status404NotFound)
    .ProducesValidationProblem();

services.MapDelete("/{serviceId:guid}", (Guid providerId, Guid serviceId, ProviderServiceStore store) =>
    store.Delete(providerId, serviceId) ? Results.NoContent() : Results.NotFound())
    .Produces(StatusCodes.Status204NoContent)
    .Produces(StatusCodes.Status404NotFound);

app.Run();
