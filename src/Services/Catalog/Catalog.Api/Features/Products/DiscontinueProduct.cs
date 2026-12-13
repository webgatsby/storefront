using Catalog.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Storefront.ServiceDefaults.Http;
using Storefront.ServiceDefaults.Security;

namespace Catalog.Api.Features.Products;

/// <summary>Products are never hard-deleted: existing orders and baskets still reference them.</summary>
public static class DiscontinueProduct
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapDelete("/products/{id:guid}", HandleAsync)
            .WithName("DiscontinueProduct")
            .RequireAuthorization(Policies.Admin);

    internal static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        CatalogDbContext db,
        HybridCache cache,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var product = await db.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            return CatalogErrors.ProductNotFound(id).ToProblem();
        }

        if (product.IsActive)
        {
            product.Discontinue(clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
            await cache.RemoveAsync(GetProductById.CacheKey(id), cancellationToken);
        }

        return TypedResults.NoContent();
    }
}
