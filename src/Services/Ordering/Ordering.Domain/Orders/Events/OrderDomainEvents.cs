using Ordering.Domain.Abstractions;

namespace Ordering.Domain.Orders.Events;

public sealed record OrderSubmittedDomainEvent(Guid OrderId) : IDomainEvent;

public sealed record OrderStockReservedDomainEvent(Guid OrderId) : IDomainEvent;

public sealed record OrderPaidDomainEvent(Guid OrderId, Guid PaymentId) : IDomainEvent;

public sealed record OrderCancelledDomainEvent(Guid OrderId, string Reason) : IDomainEvent;

public sealed record OrderShippedDomainEvent(Guid OrderId) : IDomainEvent;

public sealed record OrderCompletedDomainEvent(Guid OrderId) : IDomainEvent;

/// <summary>Money was captured for an order that can no longer be fulfilled.</summary>
public sealed record RefundRequiredDomainEvent(Guid OrderId, Guid PaymentId, string Reason) : IDomainEvent;

/// <summary>Stock was reserved for an order that is already cancelled; the reservation must be released.</summary>
public sealed record ReservationReleaseRequiredDomainEvent(Guid OrderId) : IDomainEvent;
