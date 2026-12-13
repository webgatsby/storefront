using Ordering.Application.Orders;
using Ordering.Domain.Orders;
using Storefront.Common;
using Storefront.Contracts.Events;

namespace Ordering.Api.Messaging;

/// <summary>
/// Ordering orchestrates the checkout saga; the saga state is the order itself. Each incoming event
/// is translated into one command on the aggregate. Handlers are thin by design: the rules live in
/// <see cref="Order"/>, the plumbing (inbox, retries, outbox) in Wolverine.
/// </summary>
public static partial class OrderSagaHandler
{
    public static async Task Handle(BasketCheckedOut message, OrderCommandHandler orders, ILogger<BasketCheckedOut> logger, CancellationToken cancellationToken)
    {
        var address = message.ShippingAddress;
        var command = new PlaceOrder(
            message.CheckoutId,
            message.BuyerId,
            message.BuyerEmail,
            new Address(address.Recipient, address.Street, address.City, address.PostalCode, address.Country),
            [.. message.Lines.Select(l => new OrderLineDraft(l.ProductId, l.ProductName, l.UnitPrice, l.Currency, l.Quantity))]);

        var result = await orders.PlaceAsync(command, cancellationToken);
        if (result.IsFailure)
        {
            // A checkout that violates order rules cannot succeed on retry; record it and move on.
            LogRejectedCheckout(logger, message.CheckoutId, result.Error.Code, result.Error.Message);
        }
    }

    public static Task Handle(StockReserved message, OrderCommandHandler orders, CancellationToken cancellationToken) =>
        orders.ConfirmStockReservationAsync(message.OrderId, cancellationToken).EnsureHandled();

    public static Task Handle(StockReservationFailed message, OrderCommandHandler orders, CancellationToken cancellationToken) =>
        orders.RejectStockReservationAsync(message.OrderId, message.Reason, cancellationToken).EnsureHandled();

    public static Task Handle(StockReservationExpired message, OrderCommandHandler orders, CancellationToken cancellationToken) =>
        orders.ExpireStockReservationAsync(message.OrderId, cancellationToken).EnsureHandled();

    public static Task Handle(PaymentSucceeded message, OrderCommandHandler orders, CancellationToken cancellationToken) =>
        orders.RecordPaymentAsync(message.OrderId, message.PaymentId, cancellationToken).EnsureHandled();

    public static Task Handle(PaymentFailed message, OrderCommandHandler orders, CancellationToken cancellationToken) =>
        orders.RejectPaymentAsync(message.OrderId, message.Reason, cancellationToken).EnsureHandled();

    /// <summary>
    /// Saga events refer to orders this service created, so a failure here means a bug or a lost
    /// write. Throwing lets the retry policy run and, if it persists, parks the message in the dead-letter queue.
    /// </summary>
    private static async Task EnsureHandled(this Task<Result> resultTask)
    {
        var result = await resultTask;
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"{result.Error.Code}: {result.Error.Message}");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checkout {CheckoutId} rejected: {Code} {Reason}")]
    private static partial void LogRejectedCheckout(ILogger logger, Guid checkoutId, string code, string reason);
}
