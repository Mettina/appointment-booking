using Booking.Api.Models.Notifications;
using Booking.Api.Services.Authentication;
using Booking.Api.Services.Email;

namespace Booking.Api.Services.Notifications;

public sealed class NotificationDispatcher(
    NotificationStore store,
    InMemoryUserStore users,
    EmailNotificationQueue emailQueue,
    IEmailSender emailSender,
    ILogger<NotificationDispatcher> logger)
{
    public AppNotification Add(
        Guid recipientUserId,
        Guid? appointmentId,
        string type,
        string message)
    {
        var notification = store.Add(recipientUserId, appointmentId, type, message);
        if (!emailSender.IsConfigured)
        {
            return notification;
        }

        var recipient = users.FindById(recipientUserId);
        if (recipient is null)
        {
            logger.LogError(
                "Could not queue email for notification {NotificationId}; recipient {RecipientUserId} was not found.",
                notification.Id,
                recipientUserId);
            return notification;
        }

        if (!emailQueue.TryEnqueue(new EmailNotification(
                recipient.Email,
                $"Appointment update: {type}",
                $"{message}{Environment.NewLine}{Environment.NewLine}Appointment ID: {appointmentId}")))
        {
            logger.LogError(
                "Email notification queue is full for notification {NotificationId}.",
                notification.Id);
        }

        return notification;
    }
}
