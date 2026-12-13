namespace Storefront.Contracts.Events;

/// <summary>
/// Published by Basket when a buyer submits their basket.
/// <see cref="CheckoutId"/> is stable for a given idempotency key and becomes the order id.
/// </summary>
public sealed record BasketCheckedOut(
    Guid CheckoutId,
    Guid BuyerId,
    string BuyerEmail,
    ShippingAddress ShippingAddress,
    IReadOnlyList<CheckoutLine> Lines,
    DateTimeOffset OccurredAt);

public sealed record CheckoutLine(Guid ProductId, string ProductName, decimal UnitPrice, string Currency, int Quantity);

public sealed record ShippingAddress(string Recipient, string Street, string City, string PostalCode, string Country);
