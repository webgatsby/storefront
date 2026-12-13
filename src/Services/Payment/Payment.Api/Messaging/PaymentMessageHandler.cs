using Microsoft.EntityFrameworkCore;
using Payment.Api.Data;
using Payment.Api.Domain;
using Storefront.Contracts.Events;
using Wolverine.EntityFrameworkCore;

namespace Payment.Api.Messaging;

public static class PaymentMessageHandler
{
    public static async Task Handle(
        PaymentRequested message,
        IDbContextOutbox<PaymentDbContext> outbox,
        IPaymentGateway gateway,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var existing = await outbox.DbContext.Payments.AsNoTracking()
            .SingleOrDefaultAsync(p => p.OrderId == message.OrderId, cancellationToken);

        if (existing is null)
        {
            var result = await gateway.ChargeAsync(message.OrderId, message.BuyerId, message.Amount, message.Currency, cancellationToken);

            existing = result switch
            {
                ChargeResult.Approved approved => Domain.Payment.Captured(message.OrderId, message.Amount, message.Currency, approved.ProviderReference, now),
                ChargeResult.Declined declined => Domain.Payment.Declined(message.OrderId, message.Amount, message.Currency, declined.Reason, now),
                _ => throw new InvalidOperationException($"Unexpected charge result {result.GetType().Name}."),
            };
            outbox.DbContext.Payments.Add(existing);
        }

        // Also reached on redelivery: the outcome is published again, which Ordering treats as a no-op.
        object outcome = existing.Status == PaymentStatus.Declined
            ? new PaymentFailed(message.OrderId, existing.FailureReason ?? "Declined.", now)
            : new PaymentSucceeded(message.OrderId, existing.Id, existing.Amount, existing.Currency, now);

        await outbox.PublishAsync(outcome);
        await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
    }

    public static async Task Handle(
        RefundRequested message,
        IDbContextOutbox<PaymentDbContext> outbox,
        IPaymentGateway gateway,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var payment = await outbox.DbContext.Payments.SingleOrDefaultAsync(p => p.Id == message.PaymentId, cancellationToken);
        if (payment is null || payment.Status != PaymentStatus.Captured)
        {
            return;
        }

        await gateway.RefundAsync(payment.ProviderReference!, cancellationToken);
        var now = clock.GetUtcNow();
        payment.MarkRefunded(now);

        await outbox.PublishAsync(new PaymentRefunded(payment.OrderId, payment.Id, now));
        await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
    }
}
