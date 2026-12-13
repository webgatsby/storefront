using Ordering.Domain.Orders;

namespace Ordering.Domain.Tests;

internal static class OrderBuilder
{
    public static readonly DateTimeOffset Now = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    public static readonly Address ShipTo = new("Alice", "1 Main St", "Springfield", "12345", "US");

    public static OrderLineDraft Line(decimal price = 10m, int quantity = 1, string currency = "USD", Guid? productId = null) =>
        new(productId ?? Guid.NewGuid(), "Product", price, currency, quantity);

    public static Order Submitted(params OrderLineDraft[] lines)
    {
        var order = Order.Submit(Guid.NewGuid(), Guid.NewGuid(), "alice@example.com", ShipTo, lines.Length == 0 ? [Line()] : lines, Now).Value;
        order.DequeueDomainEvents();
        return order;
    }

    public static Order StockReserved()
    {
        var order = Submitted();
        order.ConfirmStockReservation(Now);
        order.DequeueDomainEvents();
        return order;
    }

    public static Order Paid(Guid? paymentId = null)
    {
        var order = StockReserved();
        order.RecordPayment(paymentId ?? Guid.NewGuid(), Now);
        order.DequeueDomainEvents();
        return order;
    }
}
