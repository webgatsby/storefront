namespace Ordering.Domain.Orders;

public enum OrderStatus
{
    /// <summary>Accepted from checkout; waiting for Inventory to reserve stock.</summary>
    Submitted = 0,

    /// <summary>Stock is held; waiting for Payment.</summary>
    StockReserved = 1,

    Paid = 2,
    Shipped = 3,
    Completed = 4,
    Cancelled = 5,
}
