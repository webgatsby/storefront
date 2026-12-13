namespace Storefront.Contracts.Events;

public sealed record OrderItem(Guid ProductId, int Quantity);

/// <summary>Starts the checkout saga: Inventory must reserve the items.</summary>
public sealed record OrderSubmitted(Guid OrderId, IReadOnlyList<OrderItem> Items, DateTimeOffset OccurredAt);

/// <summary>Stock is reserved; Payment must charge the buyer.</summary>
public sealed record PaymentRequested(Guid OrderId, Guid BuyerId, decimal Amount, string Currency, DateTimeOffset OccurredAt);

/// <summary>Payment captured; Inventory turns the reservation into a write-off.</summary>
public sealed record OrderPaid(Guid OrderId, DateTimeOffset OccurredAt);

/// <summary>Compensation: Inventory releases any reservation held for the order.</summary>
public sealed record OrderCancelled(Guid OrderId, string Reason, DateTimeOffset OccurredAt);

/// <summary>Compensation for a payment that arrived after the order had been cancelled.</summary>
public sealed record RefundRequested(Guid OrderId, Guid PaymentId, string Reason, DateTimeOffset OccurredAt);

/// <summary>Buyer-facing status feed, consumed by Notification.</summary>
public sealed record OrderStatusChanged(
    Guid OrderId,
    Guid BuyerId,
    string BuyerEmail,
    string Status,
    decimal Total,
    string Currency,
    string? Reason,
    DateTimeOffset OccurredAt);
