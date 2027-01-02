using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Booking.Api.Models.Authentication;
using Booking.Api.Services.Authentication;
using Booking.Api.Services.Administration;
using Booking.Api.Services.RefreshTokens;
using Booking.Api.Services.Security;
using Booking.Api.Services.Email;
using Microsoft.AspNetCore.Identity;

namespace Booking.Api.Endpoints.Authentication;

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/api/auth").WithTags("Authentication");

        auth.MapPost("/register", async (
            RegisterRequest request,
            InMemoryUserStore users,
            AccountActionTokenStore actionTokens,
            IEmailSender emailSender,
            IHostEnvironment environment,
            CancellationToken cancellationToken) =>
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

            var verificationToken = actionTokens.Issue(user.Id, AccountActionType.EmailVerification);
            if (emailSender.IsConfigured)
            {
                await emailSender.SendAsync(
                    user.Email,
                    "Verify your appointment booking account",
                    $"Your email verification token is:{Environment.NewLine}{verificationToken}{Environment.NewLine}{Environment.NewLine}Submit it to POST /api/auth/verify-email. The token expires in one hour.",
                    cancellationToken);
            }

            return Results.Json(
                new
                {
                    User = new AuthenticatedUser(user.Id, user.FullName, user.Email, user.Role),
                    EmailVerificationToken = !emailSender.IsConfigured && environment.IsDevelopment()
                        ? verificationToken
                        : null
                },
                statusCode: StatusCodes.Status201Created);
        })
            .Produces(StatusCodes.Status201Created)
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

            if (!user.IsActive || !user.IsEmailVerified)
            {
                return Results.Unauthorized();
            }

            return Results.Ok(tokens.CreateToken(user));
        })
            .RequireRateLimiting("login")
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
            return user is null || !user.IsActive || !user.IsEmailVerified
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

        auth.MapGet("/me", (ClaimsPrincipal principal, InMemoryUserStore users) =>
        {
            var idValue = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            if (!Guid.TryParse(idValue, out var id))
            {
                return Results.Unauthorized();
            }

            var user = users.FindById(id);
            return user is null
                ? Results.Unauthorized()
                : Results.Ok(new AuthenticatedUser(user.Id, user.FullName, user.Email, user.Role));
        })
            .RequireAuthorization()
            .Produces<AuthenticatedUser>()
            .Produces(StatusCodes.Status401Unauthorized);

        auth.MapPost("/verify-email", (
            EmailVerificationRequest request,
            AccountActionTokenStore actionTokens,
            InMemoryUserStore users) =>
        {
            if (!actionTokens.TryConsume(
                request.Token,
                AccountActionType.EmailVerification,
                out var userId) ||
                !users.SetEmailVerified(userId))
            {
                return Results.BadRequest(new { message = "The email verification token is invalid or has expired." });
            }

            return Results.Ok(new { message = "Email verified successfully." });
        })
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest);

        auth.MapPost("/resend-verification", async (
            ForgotPasswordRequest request,
            InMemoryUserStore users,
            AccountActionTokenStore actionTokens,
            IEmailSender emailSender,
            IHostEnvironment environment,
            CancellationToken cancellationToken) =>
        {
            if (!AuthRequestValidator.IsValidEmailAddress(request.Email))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    [nameof(request.Email)] = ["A valid email address is required."]
                });
            }

            var user = users.FindByEmail(request.Email);
            string? developmentToken = null;
            if (user is not null && !user.IsEmailVerified)
            {
                var token = actionTokens.Issue(user.Id, AccountActionType.EmailVerification);
                if (emailSender.IsConfigured)
                {
                    await emailSender.SendAsync(
                        user.Email,
                        "Verify your appointment booking account",
                        $"Your email verification token is:{Environment.NewLine}{token}{Environment.NewLine}{Environment.NewLine}Submit it to POST /api/auth/verify-email. The token expires in one hour.",
                        cancellationToken);
                }
                else if (environment.IsDevelopment())
                {
                    developmentToken = token;
                }
            }

            return Results.Ok(new
            {
                message = "If the account exists and is not verified, verification instructions have been sent.",
                EmailVerificationToken = developmentToken
            });
        })
            .Produces(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        auth.MapPost("/forgot-password", async (
            ForgotPasswordRequest request,
            InMemoryUserStore users,
            AccountActionTokenStore actionTokens,
            IEmailSender emailSender,
            IHostEnvironment environment,
            CancellationToken cancellationToken) =>
        {
            if (!AuthRequestValidator.IsValidEmailAddress(request.Email))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    [nameof(request.Email)] = ["A valid email address is required."]
                });
            }

            var user = users.FindByEmail(request.Email);
            string? developmentToken = null;
            if (user is not null)
            {
                var token = actionTokens.Issue(user.Id, AccountActionType.PasswordReset);
                if (emailSender.IsConfigured)
                {
                    await emailSender.SendAsync(
                        user.Email,
                        "Reset your appointment booking password",
                        $"Your password reset token is:{Environment.NewLine}{token}{Environment.NewLine}{Environment.NewLine}Submit it to POST /api/auth/reset-password. The token expires in one hour.",
                        cancellationToken);
                }
                else if (environment.IsDevelopment())
                {
                    developmentToken = token;
                }
            }

            return Results.Ok(new
            {
                message = "If the account exists, password reset instructions have been sent.",
                ResetToken = developmentToken
            });
        })
            .Produces(StatusCodes.Status200OK)
            .ProducesValidationProblem();

        auth.MapPost("/reset-password", (
            ResetPasswordRequest request,
            AccountActionTokenStore actionTokens,
            InMemoryUserStore users,
            InMemoryRefreshTokenStore refreshTokens) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            {
                errors[nameof(request.Password)] = ["Password must be at least 8 characters."];
            }
            else if (request.Password.Length > 128)
            {
                errors[nameof(request.Password)] = ["Password must be 128 characters or fewer."];
            }
            if (!string.Equals(request.Password, request.ConfirmPassword, StringComparison.Ordinal))
            {
                errors[nameof(request.ConfirmPassword)] = ["Password confirmation does not match."];
            }
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            if (!actionTokens.TryConsume(
                request.Token,
                AccountActionType.PasswordReset,
                out var userId) ||
                !users.ResetPassword(userId, request.Password))
            {
                return Results.BadRequest(new { message = "The password reset token is invalid or has expired." });
            }

            refreshTokens.RevokeAllForUser(userId);
            return Results.Ok(new { message = "Password reset successfully." });
        })
            .Produces(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status400BadRequest);

        return auth;
    }
}
