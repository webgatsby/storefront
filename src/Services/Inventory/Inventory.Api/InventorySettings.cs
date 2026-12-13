using System.ComponentModel.DataAnnotations;

namespace Inventory.Api;

public sealed class InventorySettings
{
    public const string SectionName = "Inventory";

    /// <summary>How long stock is held for an unpaid order.</summary>
    [Range(typeof(TimeSpan), "00:00:05", "1.00:00:00")]
    public TimeSpan ReservationTtl { get; set; } = TimeSpan.FromMinutes(15);

    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan ExpirationScanInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Stock assigned to products announced by Catalog. Non-zero only for local runs.</summary>
    [Range(0, 1_000_000)]
    public int InitialStockForNewProducts { get; set; }
}
