using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Booking.Api.Endpoints.Appointments;
using Booking.Api.Endpoints.Authentication;
using Booking.Api.Endpoints.Users;
using Booking.Api.Endpoints.Security;
using Booking.Api.Endpoints.Administration;
using Booking.Api.Endpoints.AI;
using Booking.Api.Endpoints.Notifications;
using Booking.Api.Models;
using Booking.Api.Models.Authentication;
using Booking.Api.Models.Availability;
using Booking.Api.Models.Providers;
using Booking.Api.Services;
using Booking.Api.Services.Administration;
using Booking.Api.Services.AI;
using Booking.Api.Services.Appointments;
using Booking.Api.Services.Authentication;
using Booking.Api.Services.Audit;
using Booking.Api.Services.Availability;
using Booking.Api.Services.Providers;
using Booking.Api.Services.RefreshTokens;
using Booking.Api.Services.Reviews;
using Booking.Api.Services.Security;
using Booking.Api.Services.Notifications;
using Booking.Api.Services.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.OpenApi;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using Serilog.Events;

var builder = WebApplication.CreateBuilder(args);

var emailOptions = builder.Configuration.GetSection("Email:Smtp").Get<EmailOptions>() ?? new EmailOptions();
var smtpConfigurationProvided =
    !string.IsNullOrWhiteSpace(emailOptions.Host) ||
    !string.IsNullOrWhiteSpace(emailOptions.FromAddress) ||
    !string.IsNullOrWhiteSpace(emailOptions.UserName) ||
    !string.IsNullOrWhiteSpace(emailOptions.Password);
if (smtpConfigurationProvided && !emailOptions.IsConfigured)
{
    throw new InvalidOperationException("Email:Smtp requires both Host and FromAddress.");
}
if (!builder.Environment.IsDevelopment() && !emailOptions.IsConfigured)
{
    throw new InvalidOperationException("Set Email:Smtp:Host and Email:Smtp:FromAddress before running outside Development.");
}
if (emailOptions.IsConfigured &&
    (emailOptions.Port is < 1 or > 65535 ||
     !MimeKit.MailboxAddress.TryParse(emailOptions.FromAddress, out _) ||
     (string.IsNullOrWhiteSpace(emailOptions.UserName) != string.IsNullOrWhiteSpace(emailOptions.Password))))
{
    throw new InvalidOperationException("Email:Smtp configuration is invalid.");
}

var openAiOptions = builder.Configuration.GetSection("OpenAI").Get<OpenAiOptions>() ?? new OpenAiOptions();
if (openAiOptions.IsConfigured &&
    (string.IsNullOrWhiteSpace(openAiOptions.Model) ||
     !Uri.TryCreate(openAiOptions.Endpoint, UriKind.Absolute, out var openAiEndpoint) ||
     (openAiEndpoint.Scheme != Uri.UriSchemeHttps &&
      !(builder.Environment.IsDevelopment() &&
        openAiEndpoint.IsLoopback &&
        openAiEndpoint.Scheme == Uri.UriSchemeHttp))))
{
    throw new InvalidOperationException("OpenAI requires a model and an absolute HTTPS endpoint (loopback HTTP is allowed in Development).");
}
if (!builder.Environment.IsDevelopment() && !openAiOptions.IsConfigured)
{
    throw new InvalidOperationException("Set OpenAI:ApiKey before running outside Development.");
}

builder.Host.UseSerilog((_, _, loggerConfiguration) =>
    loggerConfiguration
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
        .Enrich.FromLogContext()
        .WriteTo.Console());

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Paste the access token returned by /api/auth/login.",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    options.OperationFilter<AuthorizeOperationFilter>();
});

var configuredSigningKey = builder.Configuration["Jwt:SigningKey"];
var generatedDevelopmentKey = false;
if (string.IsNullOrWhiteSpace(configuredSigningKey))
{
    if (!builder.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("Set Jwt:SigningKey in configuration before running outside Development.");
    }

    configuredSigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    generatedDevelopmentKey = true;
}

if (Encoding.UTF8.GetByteCount(configuredSigningKey) < 32)
{
    throw new InvalidOperationException("Jwt:SigningKey must contain at least 32 bytes.");
}

var jwtOptions = new JwtOptions(
    configuredSigningKey,
    builder.Configuration["Jwt:Issuer"] ?? "AppointmentBookingApi",
    builder.Configuration["Jwt:Audience"] ?? "AppointmentBookingClient");
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = JwtRegisteredClaimNames.Name,
            RoleClaimType = "role"
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IPasswordHasher<UserAccount>, PasswordHasher<UserAccount>>();
builder.Services.AddSingleton<InMemoryUserStore>();
builder.Services.AddSingleton<InMemoryRefreshTokenStore>();
builder.Services.AddSingleton<AccountActionTokenStore>();
builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<ProviderServiceStore>();
builder.Services.AddSingleton<WeeklyAvailabilityStore>();
builder.Services.AddSingleton<BlockedPeriodStore>();
builder.Services.AddSingleton<AppointmentStore>();
builder.Services.AddSingleton<ReviewStore>();
builder.Services.AddSingleton<NotificationStore>();
builder.Services.AddSingleton<EmailOptions>(emailOptions);
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<EmailNotificationQueue>();
builder.Services.AddSingleton<NotificationDispatcher>();
builder.Services.AddHostedService<EmailNotificationWorker>();
builder.Services.AddSingleton<AppointmentAuditStore>();
builder.Services.AddSingleton<AssistantService>();
builder.Services.AddHttpClient<OpenAiAssistantService>(client =>
    client.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddSingleton(openAiOptions);

var app = builder.Build();

var adminEmail = builder.Configuration["Admin:Email"];
var adminPassword = builder.Configuration["Admin:Password"];
if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword))
{
    var users = app.Services.GetRequiredService<InMemoryUserStore>();
    users.CreateAdmin(
        builder.Configuration["Admin:FullName"] ?? "Administrator",
        adminEmail,
        adminPassword);
}

if (generatedDevelopmentKey)
{
    app.Logger.LogWarning("No Jwt:SigningKey was configured. A temporary development key was generated; tokens will be invalid after restarting the API.");
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuthEndpoints();
app.MapUserEndpoints();
app.MapAppointmentEndpoints();
app.MapAssistantEndpoints();
app.MapAdminEndpoints();
app.MapNotificationEndpoints();

var services = app.MapGroup("/api/providers/{providerId:guid}/services")
    .WithTags("Provider services")
    .RequireAuthorization(new AuthorizeAttribute { Roles = "Provider" })
    .AddEndpointFilter(async (context, next) =>
    {
        var providerIdValue = context.HttpContext.Request.RouteValues["providerId"]?.ToString();
        var userIdValue = context.HttpContext.User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(providerIdValue, out var providerId) ||
            !Guid.TryParse(userIdValue, out var userId) ||
            providerId != userId)
        {
            return Results.Forbid();
        }

        return await next(context);
    });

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

var availability = app.MapGroup("/api/providers/{providerId:guid}/availability")
    .WithTags("Provider availability")
    .RequireAuthorization(new AuthorizeAttribute { Roles = "Provider" })
    .AddEndpointFilter(async (context, next) =>
    {
        var providerIdValue = context.HttpContext.Request.RouteValues["providerId"]?.ToString();
        var userIdValue = context.HttpContext.User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(providerIdValue, out var providerId) ||
            !Guid.TryParse(userIdValue, out var userId) ||
            providerId != userId)
        {
            return Results.Forbid();
        }

        return await next(context);
    });

availability.MapGet("/weekly", (Guid providerId, WeeklyAvailabilityStore store) =>
{
    var schedule = store.GetForProvider(providerId);
    return schedule is null ? Results.NotFound() : Results.Ok(schedule);
})
    .WithSummary("Get the provider's weekly working hours")
    .WithDescription("Times are recurring local times in the returned provider time zone.")
    .Produces<WeeklyAvailability>()
    .Produces(StatusCodes.Status404NotFound);

availability.MapPut("/weekly", (
    Guid providerId,
    WeeklyAvailabilityRequest request,
    WeeklyAvailabilityStore store) =>
{
    var errors = WeeklyAvailabilityValidator.Validate(request);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    return Results.Ok(store.SetForProvider(providerId, request));
})
    .WithSummary("Replace the provider's weekly working hours")
    .WithDescription("Times are recurring local times. Use a valid time-zone ID and HH:mm values; omitted days are closed.")
    .Produces<WeeklyAvailability>()
    .ProducesValidationProblem();

var blockedPeriods = app.MapGroup("/api/providers/{providerId:guid}/availability/blocked-periods")
    .WithTags("Provider availability")
    .RequireAuthorization(new AuthorizeAttribute { Roles = "Provider" })
    .AddEndpointFilter(async (context, next) =>
    {
        var providerIdValue = context.HttpContext.Request.RouteValues["providerId"]?.ToString();
        var userIdValue = context.HttpContext.User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(providerIdValue, out var providerId) ||
            !Guid.TryParse(userIdValue, out var userId) ||
            providerId != userId)
        {
            return Results.Forbid();
        }

        return await next(context);
    });

blockedPeriods.MapGet("", (Guid providerId, BlockedPeriodStore store) =>
    Results.Ok(store.GetForProvider(providerId)))
    .WithSummary("List the provider's blocked periods")
    .Produces<BlockedPeriod[]>();

blockedPeriods.MapGet("/{periodId:guid}", (
    Guid providerId,
    Guid periodId,
    BlockedPeriodStore store) =>
{
    var period = store.GetForProvider(providerId, periodId);
    return period is null ? Results.NotFound() : Results.Ok(period);
})
    .WithSummary("Get a blocked period")
    .Produces<BlockedPeriod>()
    .Produces(StatusCodes.Status404NotFound);

blockedPeriods.MapPost("", (
    Guid providerId,
    BlockedPeriodRequest request,
    BlockedPeriodStore store) =>
{
    var errors = BlockedPeriodValidator.Validate(request);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    var created = store.AddIfNotOverlapping(providerId, request);
    if (created is null)
    {
        return Results.Conflict(new { message = "Blocked periods cannot overlap." });
    }

    return Results.Created(
        $"/api/providers/{providerId}/availability/blocked-periods/{created.Id}",
        created);
})
    .WithSummary("Add a date-specific unavailable period")
    .WithDescription("Timestamps may include a time-zone offset; the API stores them in UTC.")
    .Produces<BlockedPeriod>(StatusCodes.Status201Created)
    .ProducesValidationProblem()
    .Produces(StatusCodes.Status409Conflict);

blockedPeriods.MapDelete("/{periodId:guid}", (
    Guid providerId,
    Guid periodId,
    BlockedPeriodStore store) =>
    store.Delete(providerId, periodId) ? Results.NoContent() : Results.NotFound())
    .WithSummary("Remove a blocked period")
    .Produces(StatusCodes.Status204NoContent)
    .Produces(StatusCodes.Status404NotFound);

app.Run();

public partial class Program
{
}
