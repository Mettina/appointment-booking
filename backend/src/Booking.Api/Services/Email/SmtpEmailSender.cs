using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Booking.Api.Services.Email;

public sealed class SmtpEmailSender(EmailOptions options) : IEmailSender
{
    public bool IsConfigured => options.IsConfigured;

    public async Task SendAsync(
        string recipient,
        string subject,
        string textBody,
        CancellationToken cancellationToken = default)
    {
        ValidateConfiguration();

        var host = options.Host ?? throw new InvalidOperationException("SMTP host is not configured.");
        var fromAddress = options.FromAddress ?? throw new InvalidOperationException("SMTP sender address is not configured.");
        var message = new MimeMessage();
        var fromMailbox = MailboxAddress.Parse(fromAddress);
        fromMailbox.Name = options.FromName;
        message.From.Add(fromMailbox);
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = textBody };

        using var client = new SmtpClient();
        var security = options.UseSsl
            ? SecureSocketOptions.SslOnConnect
            : SecureSocketOptions.StartTls;

        await client.ConnectAsync(host, options.Port, security, cancellationToken);
        var userName = options.UserName;
        if (!string.IsNullOrWhiteSpace(userName))
        {
            var password = options.Password ?? throw new InvalidOperationException("SMTP password is not configured.");
            await client.AuthenticateAsync(userName, password, cancellationToken);
        }

        await client.SendAsync(FormatOptions.Default, message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }

    private void ValidateConfiguration()
    {
        if (!options.IsConfigured ||
            options.Port is < 1 or > 65535 ||
            !MailboxAddress.TryParse(options.FromAddress, out _) ||
            (string.IsNullOrWhiteSpace(options.UserName) != string.IsNullOrWhiteSpace(options.Password)))
        {
            throw new InvalidOperationException(
                "Email SMTP configuration is incomplete. Set Email:Smtp:Host, Port, FromAddress, and both or neither of UserName and Password.");
        }
    }
}
