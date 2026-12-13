using Storefront.Contracts.Events;

namespace Notification.Api.Tests;

public sealed class NotificationTests
{
    [Theory]
    [InlineData("Submitted", "received")]
    [InlineData("Paid", "confirmed")]
    [InlineData("Shipped", "shipped")]
    [InlineData("Cancelled", "cancelled")]
    public void Buyer_facing_statuses_produce_an_email(string status, string subjectWord)
    {
        var mail = OrderStatusNotificationHandler.Compose(Changed(status, reason: "Out of stock"));

        mail.ShouldNotBeNull();
        mail.To.ShouldBe("alice@example.com");
        mail.Subject.ShouldContain(subjectWord);
        if (status is "Submitted" or "Paid")
        {
            mail.Body.ShouldContain("12.30 USD");
        }
    }

    [Fact]
    public void Cancellation_email_explains_why() =>
        OrderStatusNotificationHandler.Compose(Changed("Cancelled", reason: "Payment failed"))!.Body.ShouldContain("Payment failed");

    [Fact]
    public void Internal_statuses_are_not_emailed() =>
        OrderStatusNotificationHandler.Compose(Changed("Completed")).ShouldBeNull();

    [Theory]
    [InlineData("Endpoint=smtp://mail.internal:2525", "mail.internal", 2525)]
    [InlineData(null, "localhost", 1025)]
    public void Smtp_settings_come_from_the_connection_string(string? connectionString, string host, int port)
    {
        var settings = SmtpSettings.FromConnectionString(connectionString, "shop@example.com");

        (settings.Host, settings.Port, settings.From).ShouldBe((host, port, "shop@example.com"));
    }

    private static OrderStatusChanged Changed(string status, string? reason = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "alice@example.com", status, 12.3m, "USD", reason, DateTimeOffset.UtcNow);
}
