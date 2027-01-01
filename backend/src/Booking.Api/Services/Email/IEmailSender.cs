namespace Booking.Api.Services.Email;

public interface IEmailSender
{
    bool IsConfigured { get; }

    Task SendAsync(
        string recipient,
        string subject,
        string textBody,
        CancellationToken cancellationToken = default);
}
