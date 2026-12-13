using Catalog.Api.Data;
using Catalog.Api.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Storefront.ServiceDefaults.Http;
using Storefront.ServiceDefaults.Security;

namespace Catalog.Api.Features.Products;

public static class UpdateProduct
{
    public sealed record Request(string Name, string Description, decimal Price, Guid CategoryId);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(r => r.Name).NotEmpty().MaximumLength(Product.NameMaxLength);
            RuleFor(r => r.Description).MaximumLength(Product.DescriptionMaxLength);
            RuleFor(r => r.Price).GreaterThan(0).PrecisionScale(12, 2, ignoreTrailingZeros: true);
            RuleFor(r => r.CategoryId).NotEmpty();
        }
    }

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPut("/products/{id:guid}", HandleAsync)
            .WithName("UpdateProduct")
            .WithValidation<Request>()
            .RequireAuthorization(Policies.Admin);

    internal static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Request request,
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

        if (!await db.Categories.AnyAsync(c => c.Id == request.CategoryId, cancellationToken))
        {
            return CatalogErrors.CategoryNotFound(request.CategoryId).ToProblem();
        }

        product.Update(request.Name.Trim(), request.Description.Trim(), request.Price, request.CategoryId, clock.GetUtcNow());

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return CatalogErrors.ConcurrentUpdate().ToProblem();
        }

        await cache.RemoveAsync(GetProductById.CacheKey(id), cancellationToken);
        return TypedResults.NoContent();
    }
}
