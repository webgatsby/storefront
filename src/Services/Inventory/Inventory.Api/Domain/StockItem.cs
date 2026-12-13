namespace Inventory.Api.Domain;

public sealed class StockItem
{
    private StockItem()
    {
    }

    public Guid ProductId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;

    /// <summary>Physically in the warehouse.</summary>
    public int OnHand { get; private set; }

    /// <summary>Held for unpaid orders; a subset of <see cref="OnHand"/>.</summary>
    public int Reserved { get; private set; }

    public int Available => OnHand - Reserved;

    public static StockItem Create(Guid productId, string productName, int onHand) =>
        new() { ProductId = productId, ProductName = productName, OnHand = onHand };

    public bool TrySetOnHand(int onHand)
    {
        if (onHand < Reserved)
        {
            return false;
        }

        OnHand = onHand;
        return true;
    }

    public void Reserve(int quantity)
    {
        if (quantity > Available)
        {
            throw new InvalidOperationException($"Cannot reserve {quantity} of {ProductId}: only {Available} available.");
        }

        Reserved += quantity;
    }

    public void Release(int quantity) => Reserved = Math.Max(0, Reserved - quantity);

    /// <summary>A paid reservation leaves the warehouse.</summary>
    public void WriteOffReserved(int quantity)
    {
        Reserved = Math.Max(0, Reserved - quantity);
        OnHand = Math.Max(0, OnHand - quantity);
    }

    public void Restock(int quantity) => OnHand += quantity;

    /// <summary>Removes up to <paramref name="quantity"/> unreserved units; returns how many were missing.</summary>
    public int TakeFromAvailable(int quantity)
    {
        var taken = Math.Min(quantity, Math.Max(0, Available));
        OnHand -= taken;
        return quantity - taken;
    }
}
