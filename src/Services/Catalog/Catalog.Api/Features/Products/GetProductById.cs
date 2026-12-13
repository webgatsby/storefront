using Catalog.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;

namespace Catalog.Api.Features.Products;

public static class GetProductById
{
    public sealed record Response(
        Guid Id,
        string Name,
        string Description,
        decimal Price,
        string Currency,
        Guid CategoryId,
        bool IsActive,
        DateTimeOffset UpdatedAt);

    public static string CacheKey(Guid id) => $"catalog:product:{id:N}";

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/products/{id:guid}", HandleAsync)
            .WithName("GetProductById")
            .WithSummary("Product details. Served from a two-level cache (memory + Redis).")
            .AllowAnonymous();

    internal static async Task<Results<Ok<Response>, NotFound>> HandleAsync(
        Guid id,
        CatalogDbContext db,
        HybridCache cache,
        CatalogSettings settings,
        CancellationToken cancellationToken)
    {
        // HybridCache also collapses concurrent misses for the same key into a single query (stampede protection).
        var product = await cache.GetOrCreateAsync(
            CacheKey(id),
            (db, id, settings.Currency),
            static async (state, ct) => await state.db.Products
                .AsNoTracking()
                .Where(p => p.Id == state.id)
                .Select(p => new Response(p.Id, p.Name, p.Description, p.Price, state.Currency, p.CategoryId, p.IsActive, p.UpdatedAt))
                .SingleOrDefaultAsync(ct),
            cancellationToken: cancellationToken);

        return product is null ? TypedResults.NotFound() : TypedResults.Ok(product);
    }
}
