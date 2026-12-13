using Storefront.Common;

namespace Basket.Api.Domain;

public sealed record PricedProduct(Guid Id, string Name, decimal Price, string Currency, bool IsAvailable);

/// <summary>Authoritative prices come from Catalog; the client never supplies them.</summary>
public interface ICatalogPricing
{
    Task<Result<IReadOnlyDictionary<Guid, PricedProduct>>> GetProductsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}
