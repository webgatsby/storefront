using System.ComponentModel.DataAnnotations;

namespace Catalog.Api;

public sealed class CatalogSettings
{
    public const string SectionName = "Catalog";

    /// <summary>ISO 4217 code. The store sells in a single currency.</summary>
    [Required]
    [StringLength(3, MinimumLength = 3)]
    public string Currency { get; set; } = "USD";

    public bool SeedSampleData { get; set; }
}
