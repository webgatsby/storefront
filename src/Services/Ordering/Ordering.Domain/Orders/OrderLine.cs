namespace Ordering.Domain.Orders;

/// <summary>
/// Name and price are copied at checkout: later catalog changes must not alter an order that was already placed.
/// </summary>
public sealed class OrderLine
{
    private OrderLine()
    {
    }

    internal OrderLine(Guid productId, string productName, Money unitPrice, int quantity)
    {
        ProductId = productId;
        ProductName = productName;
        UnitPrice = unitPrice;
        Quantity = quantity;
    }

    public Guid ProductId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;

    public Money UnitPrice { get; private set; }

    public int Quantity { get; private set; }

    public Money Total => UnitPrice.Multiply(Quantity);
}

public sealed record OrderLineDraft(Guid ProductId, string ProductName, decimal UnitPrice, string Currency, int Quantity);
