using Booking.Api.Models.Notifications;

namespace Booking.Api.Services.Notifications;

public sealed class NotificationStore
{
    private readonly object _lock = new();
    private readonly Dictionary<Guid, AppNotification> _notifications = [];

    public AppNotification[] GetForUser(Guid userId)
    {
        lock (_lock)
        {
            return _notifications.Values
                .Where(notification => notification.RecipientUserId == userId)
                .OrderByDescending(notification => notification.CreatedAtUtc)
                .ToArray();
        }
    }

    public AppNotification Add(
        Guid recipientUserId,
        Guid? appointmentId,
        string type,
        string message)
    {
        var notification = new AppNotification(
            Guid.NewGuid(),
            recipientUserId,
            appointmentId,
            type,
            message,
            false,
            DateTimeOffset.UtcNow);
        lock (_lock)
        {
            _notifications.Add(notification.Id, notification);
        }
        return notification;
    }

    public AppNotification? MarkRead(Guid userId, Guid notificationId)
    {
        lock (_lock)
        {
            if (!_notifications.TryGetValue(notificationId, out var notification) ||
                notification.RecipientUserId != userId)
            {
                return null;
            }

            var updated = notification with { IsRead = true };
            _notifications[notificationId] = updated;
            return updated;
        }
    }
}
