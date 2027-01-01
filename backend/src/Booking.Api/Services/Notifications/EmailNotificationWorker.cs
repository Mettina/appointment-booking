using System.IO;
using System.Net.Sockets;
using Booking.Api.Services.Email;
using MailKit.Net.Smtp;

namespace Booking.Api.Services.Notifications;

public sealed class EmailNotificationWorker(
    EmailNotificationQueue queue,
    IEmailSender sender,
    ILogger<EmailNotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var notification in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await sender.SendAsync(
                    notification.Recipient,
                    notification.Subject,
                    notification.Message,
                    stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (
                exception is SmtpCommandException or
                SmtpProtocolException or
                MailKit.Security.AuthenticationException or
                IOException or
                SocketException)
            {
                logger.LogError(
                    exception,
                    "Could not send appointment email notification to {Recipient}.",
                    notification.Recipient);
            }
        }
    }
}
