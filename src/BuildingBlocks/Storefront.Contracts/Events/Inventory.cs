namespace Storefront.Contracts.Events;

public sealed record StockReserved(Guid OrderId, DateTimeOffset ExpiresAt, DateTimeOffset OccurredAt);

public sealed record StockReservationFailed(Guid OrderId, string Reason, DateTimeOffset OccurredAt);

/// <summary>The reservation outlived its TTL without the order being paid and was released.</summary>
public sealed record StockReservationExpired(Guid OrderId, DateTimeOffset OccurredAt);
