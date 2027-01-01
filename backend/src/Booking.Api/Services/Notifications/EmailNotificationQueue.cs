using System.Threading.Channels;
using Booking.Api.Services.Email;

namespace Booking.Api.Services.Notifications;

public sealed class EmailNotificationQueue
{
    private readonly Channel<EmailNotification> _channel =
        Channel.CreateBounded<EmailNotification>(new BoundedChannelOptions(500)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public bool TryEnqueue(EmailNotification notification) =>
        _channel.Writer.TryWrite(notification);

    public IAsyncEnumerable<EmailNotification> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

public sealed record EmailNotification(string Recipient, string Subject, string Message);
