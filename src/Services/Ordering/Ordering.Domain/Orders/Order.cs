using Ordering.Domain.Abstractions;
using Ordering.Domain.Orders.Events;
using Storefront.Common;

namespace Ordering.Domain.Orders;

/// <summary>
/// The order and its life cycle. Every state change goes through a method that checks the
/// transition and raises a domain event; the application layer turns those into integration events.
/// Messages may arrive more than once or out of order, so transitions that were already applied
/// succeed without raising anything.
/// </summary>
public sealed class Order : AggregateRoot
{
    private readonly List<OrderLine> _lines = [];

    private Order()
    {
    }

    public Guid Id { get; private set; }

    public Guid BuyerId { get; private set; }

    public string BuyerEmail { get; private set; } = string.Empty;

    public Address ShippingAddress { get; private set; } = null!;

    public IReadOnlyList<OrderLine> Lines => _lines;

    public OrderStatus Status { get; private set; }

    public Money Total { get; private set; }

    public Guid? PaymentId { get; private set; }

    public string? CancellationReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<Order> Submit(
        Guid orderId,
        Guid buyerId,
        string buyerEmail,
        Address shippingAddress,
        IReadOnlyCollection<OrderLineDraft> lines,
        DateTimeOffset now)
    {
        if (lines.Count == 0)
        {
            return Result.Failure<Order>(OrderErrors.NoLines);
        }

        if (lines.Count > OrderErrors.MaxLines)
        {
            return Result.Failure<Order>(OrderErrors.TooManyLines);
        }

        if (lines.Any(l => l.Quantity <= 0))
        {
            return Result.Failure<Order>(OrderErrors.NonPositiveQuantity);
        }

        if (lines.Select(l => l.ProductId).Distinct().Count() != lines.Count)
        {
            return Result.Failure<Order>(OrderErrors.DuplicateProduct);
        }

        var currency = lines.First().Currency;
        if (lines.Any(l => l.Currency != currency))
        {
            return Result.Failure<Order>(OrderErrors.MixedCurrencies);
        }

        var order = new Order
        {
            Id = orderId,
            BuyerId = buyerId,
            BuyerEmail = buyerEmail,
            ShippingAddress = shippingAddress,
            Status = OrderStatus.Submitted,
            Total = Money.Zero(currency),
            CreatedAt = now,
            UpdatedAt = now,
        };

        foreach (var draft in lines)
        {
            var price = Money.Create(draft.UnitPrice, draft.Currency);
            if (price.IsFailure)
            {
                return Result.Failure<Order>(price.Error);
            }

            var line = new OrderLine(draft.ProductId, draft.ProductName, price.Value, draft.Quantity);
            order._lines.Add(line);
            order.Total = order.Total.Add(line.Total);
        }

        order.Raise(new OrderSubmittedDomainEvent(order.Id));
        return order;
    }

    public Result ConfirmStockReservation(DateTimeOffset now)
    {
        switch (Status)
        {
            case OrderStatus.Submitted:
                Transition(OrderStatus.StockReserved, now);
                Raise(new OrderStockReservedDomainEvent(Id));
                return Result.Success();

            case OrderStatus.Cancelled:
                // The reservation raced with a cancellation: give the stock back.
                Raise(new ReservationReleaseRequiredDomainEvent(Id));
                return Result.Success();

            default:
                return Result.Success();
        }
    }

    public Result RejectStockReservation(string reason, DateTimeOffset now) =>
        Status == OrderStatus.Submitted
            ? CancelInternal($"Out of stock: {reason}", now)
            : Result.Success();

    public Result ExpireStockReservation(DateTimeOffset now) =>
        Status is OrderStatus.Submitted or OrderStatus.StockReserved
            ? CancelInternal("Payment was not completed in time.", now)
            : Result.Success();

    public Result RecordPayment(Guid paymentId, DateTimeOffset now)
    {
        switch (Status)
        {
            case OrderStatus.StockReserved:
                PaymentId = paymentId;
                Transition(OrderStatus.Paid, now);
                Raise(new OrderPaidDomainEvent(Id, paymentId));
                return Result.Success();

            case OrderStatus.Cancelled when PaymentId != paymentId:
                // Money arrived after the order was cancelled (e.g. the reservation expired): return it.
                PaymentId = paymentId;
                UpdatedAt = now;
                Raise(new RefundRequiredDomainEvent(Id, paymentId, CancellationReason ?? "Order cancelled."));
                return Result.Success();

            case OrderStatus.Paid or OrderStatus.Shipped or OrderStatus.Completed or OrderStatus.Cancelled:
                return Result.Success();

            default:
                return OrderErrors.InvalidTransition(Status, "record a payment for");
        }
    }

    public Result RejectPayment(string reason, DateTimeOffset now) =>
        Status == OrderStatus.StockReserved
            ? CancelInternal($"Payment failed: {reason}", now)
            : Result.Success();

    /// <summary>Cancellation requested by the buyer or an administrator.</summary>
    public Result Cancel(string reason, DateTimeOffset now) =>
        Status switch
        {
            OrderStatus.Cancelled => Result.Success(),
            OrderStatus.Shipped or OrderStatus.Completed => OrderErrors.InvalidTransition(Status, "cancel"),
            _ => CancelInternal(reason, now),
        };

    public Result Ship(DateTimeOffset now)
    {
        if (Status == OrderStatus.Shipped)
        {
            return Result.Success();
        }

        if (Status != OrderStatus.Paid)
        {
            return OrderErrors.InvalidTransition(Status, "ship");
        }

        Transition(OrderStatus.Shipped, now);
        Raise(new OrderShippedDomainEvent(Id));
        return Result.Success();
    }

    public Result Complete(DateTimeOffset now)
    {
        if (Status == OrderStatus.Completed)
        {
            return Result.Success();
        }

        if (Status != OrderStatus.Shipped)
        {
            return OrderErrors.InvalidTransition(Status, "complete");
        }

        Transition(OrderStatus.Completed, now);
        Raise(new OrderCompletedDomainEvent(Id));
        return Result.Success();
    }

    private Result CancelInternal(string reason, DateTimeOffset now)
    {
        var wasPaid = Status == OrderStatus.Paid;

        CancellationReason = reason;
        Transition(OrderStatus.Cancelled, now);
        Raise(new OrderCancelledDomainEvent(Id, reason));

        if (wasPaid && PaymentId is { } paymentId)
        {
            Raise(new RefundRequiredDomainEvent(Id, paymentId, reason));
        }

        return Result.Success();
    }

    private void Transition(OrderStatus to, DateTimeOffset now)
    {
        Status = to;
        UpdatedAt = now;
    }
}
