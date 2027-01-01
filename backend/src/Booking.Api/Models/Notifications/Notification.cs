namespace Booking.Api.Models.Notifications;

public sealed record AppNotification(
    Guid Id,
    Guid RecipientUserId,
    Guid? AppointmentId,
    string Type,
    string Message,
    bool IsRead,
    DateTimeOffset CreatedAtUtc);
