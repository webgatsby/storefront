using Catalog.Api.Data;
using Catalog.Api.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Storefront.Common;
using Storefront.Contracts.Events;
using Storefront.ServiceDefaults.Http;
using Storefront.ServiceDefaults.Security;
using Wolverine.EntityFrameworkCore;

namespace Catalog.Api.Features.Products;

public static class CreateProduct
{
    public sealed record Request(string Name, string Description, decimal Price, Guid CategoryId);

    public sealed record Response(Guid Id);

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
        app.MapPost("/products", HandleAsync)
            .WithName("CreateProduct")
            .WithValidation<Request>()
            .RequireAuthorization(Policies.Admin);

    internal static async Task<Results<CreatedAtRoute<Response>, ProblemHttpResult>> HandleAsync(
        Request request,
        IDbContextOutbox<CatalogDbContext> outbox,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var db = outbox.DbContext;
        if (!await db.Categories.AnyAsync(c => c.Id == request.CategoryId, cancellationToken))
        {
            return CatalogErrors.CategoryNotFound(request.CategoryId).ToProblem();
        }

        var now = clock.GetUtcNow();
        var product = Product.Create(request.Name.Trim(), request.Description.Trim(), request.Price, request.CategoryId, now);
        db.Products.Add(product);

        // The event is stored in the outbox table within the same transaction as the product
        // and relayed to the broker after commit.
        await outbox.PublishAsync(new ProductCreated(product.Id, product.Name, now));
        await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);

        return TypedResults.CreatedAtRoute(new Response(product.Id), "GetProductById", new { id = product.Id });
    }
}

internal static class CatalogErrors
{
    public static Error CategoryNotFound(Guid id) =>
        Error.Validation("catalog.category_not_found", $"Category '{id}' does not exist.");

    public static Error ProductNotFound(Guid id) =>
        Error.NotFound("catalog.product_not_found", $"Product '{id}' does not exist.");

    public static Error ConcurrentUpdate() =>
        Error.Conflict("catalog.concurrent_update", "The product was modified by someone else. Reload and retry.");

    public static Error SlugTaken(string slug) =>
        Error.Conflict("catalog.slug_taken", $"Category slug '{slug}' is already in use.");
}
