using System.Globalization;
using Storefront.Contracts.Events;

namespace Notification.Api;

/// <summary>
/// Turns order status changes into buyer emails. The durable inbox guarantees a redelivered event
/// is processed once; an SMTP failure throws, so the retry policy re-attempts the send.
/// </summary>
public static class OrderStatusNotificationHandler
{
    public static Task Handle(OrderStatusChanged message, IEmailSender email, CancellationToken cancellationToken) =>
        Compose(message) is { } mail
            ? email.SendAsync(mail, cancellationToken)
            : Task.CompletedTask;

    public static EmailMessage? Compose(OrderStatusChanged message)
    {
        var reference = message.OrderId.ToString("N")[^8..].ToUpperInvariant();
        var total = string.Create(CultureInfo.InvariantCulture, $"{message.Total:0.00} {message.Currency}");

        return message.Status switch
        {
            "Submitted" => new EmailMessage(message.BuyerEmail, $"Order {reference} received",
                $"We have received your order {reference} for {total} and are reserving the items."),
            "Paid" => new EmailMessage(message.BuyerEmail, $"Order {reference} confirmed",
                $"Payment of {total} received. Your order {reference} is being prepared for shipping."),
            "Shipped" => new EmailMessage(message.BuyerEmail, $"Order {reference} shipped",
                $"Your order {reference} is on its way."),
            "Cancelled" => new EmailMessage(message.BuyerEmail, $"Order {reference} cancelled",
                $"Your order {reference} was cancelled. Reason: {message.Reason ?? "not specified"}. Any captured payment will be refunded."),
            _ => null,
        };
    }
}
