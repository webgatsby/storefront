using System.Data.Common;
using MailKit;
using MailKit.Net.Smtp;
using MimeKit;

namespace Notification.Api;

public sealed record EmailMessage(string To, string Subject, string Body);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

public sealed class SmtpSettings
{
    public string Host { get; set; } = "localhost";

    public int Port { get; set; } = 1025;

    public string From { get; set; } = "orders@storefront.local";

    /// <summary>Reads the Aspire-style connection string <c>Endpoint=smtp://host:port</c>.</summary>
    public static SmtpSettings FromConnectionString(string? connectionString, string from)
    {
        var settings = new SmtpSettings { From = from };
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return settings;
        }

        var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
        if (builder.TryGetValue("Endpoint", out var endpoint) && Uri.TryCreate(endpoint?.ToString(), UriKind.Absolute, out var uri))
        {
            settings.Host = uri.Host;
            settings.Port = uri.Port;
        }

        return settings;
    }
}

internal sealed class SmtpEmailSender(SmtpSettings settings) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        using var mime = new MimeMessage();
        mime.From.Add(MailboxAddress.Parse(settings.From));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new TextPart("plain") { Text = message.Body };

        using var client = new SmtpClient();
        await client.ConnectAsync(settings.Host, settings.Port, MailKit.Security.SecureSocketOptions.None, cancellationToken);
        await client.SendAsync(mime, cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);
    }
}
