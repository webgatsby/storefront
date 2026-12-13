using Ordering.Domain.Orders;

namespace Ordering.Application.Orders;

public sealed record PlaceOrder(
    Guid OrderId,
    Guid BuyerId,
    string BuyerEmail,
    Address ShippingAddress,
    IReadOnlyCollection<OrderLineDraft> Lines);

/// <summary>Who is asking for a buyer-initiated change; administrators may act on any order.</summary>
public sealed record Requester(Guid UserId, bool IsAdmin)
{
    public bool CanAccess(Guid buyerId) => IsAdmin || UserId == buyerId;
}
