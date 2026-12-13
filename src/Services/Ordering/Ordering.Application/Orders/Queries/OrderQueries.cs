namespace Ordering.Application.Orders.Queries;

public sealed record OrderSummary(Guid Id, string Status, decimal Total, string Currency, int ItemCount, DateTimeOffset CreatedAt);

public sealed record OrderDetails(
    Guid Id,
    Guid BuyerId,
    string Status,
    decimal Total,
    string Currency,
    string? CancellationReason,
    OrderAddress ShippingAddress,
    IReadOnlyList<OrderLineDetails> Lines,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record OrderAddress(string Recipient, string Street, string City, string PostalCode, string Country);

public sealed record OrderLineDetails(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record OrderPage(IReadOnlyList<OrderSummary> Items, string? NextCursor);

/// <summary>
/// Read side. Implemented with hand-written SQL rather than the aggregate: queries need flat,
/// paged projections, not behaviour (CQRS without separate stores).
/// </summary>
public interface IOrderQueries
{
    Task<OrderDetails?> GetAsync(Guid orderId, CancellationToken cancellationToken);

    Task<OrderPage> ListForBuyerAsync(Guid buyerId, string? cursor, int limit, CancellationToken cancellationToken);
}
