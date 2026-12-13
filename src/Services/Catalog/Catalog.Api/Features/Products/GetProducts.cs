using System.Buffers.Text;
using System.Text;
using Catalog.Api.Data;
using Catalog.Api.Data.Configurations;
using Catalog.Api.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using Storefront.ServiceDefaults.Http;

namespace Catalog.Api.Features.Products;

public static class GetProducts
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public sealed record Query(
        Guid? CategoryId,
        decimal? MinPrice,
        decimal? MaxPrice,
        string? Search,
        string? Cursor,
        int? Limit);

    public sealed record Response(IReadOnlyList<ProductSummary> Items, string? NextCursor);

    public sealed record ProductSummary(Guid Id, string Name, decimal Price, string Currency, Guid CategoryId);

    internal sealed class Validator : AbstractValidator<Query>
    {
        public Validator()
        {
            RuleFor(q => q.Limit).InclusiveBetween(1, MaxPageSize);
            RuleFor(q => q.MinPrice).GreaterThanOrEqualTo(0);
            RuleFor(q => q.MaxPrice).GreaterThanOrEqualTo(q => q.MinPrice ?? 0);
            RuleFor(q => q.Search).MaximumLength(200);
            RuleFor(q => q.Cursor).Must(c => c is null || Cursor.TryDecode(c, out _)).WithMessage("Cursor is malformed.");
        }
    }

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/products", HandleAsync)
            .WithName("GetProducts")
            .WithSummary("Browse active products: filter, full-text search, keyset pagination ordered by name.")
            .WithValidation<Query>()
            .AllowAnonymous();

    internal static async Task<Ok<Response>> HandleAsync(
        [AsParameters] Query query,
        CatalogDbContext db,
        CatalogSettings settings,
        CancellationToken cancellationToken)
    {
        var limit = query.Limit ?? DefaultPageSize;
        var products = db.Products.AsNoTracking().Where(p => p.IsActive);

        if (query.CategoryId is { } categoryId)
        {
            products = products.Where(p => p.CategoryId == categoryId);
        }

        if (query.MinPrice is { } min)
        {
            products = products.Where(p => p.Price >= min);
        }

        if (query.MaxPrice is { } max)
        {
            products = products.Where(p => p.Price <= max);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            products = products.Where(p =>
                EF.Property<NpgsqlTsVector>(p, ProductConfiguration.SearchVector)
                    .Matches(EF.Functions.WebSearchToTsQuery(ProductConfiguration.SearchConfiguration, query.Search)));
        }

        if (query.Cursor is not null && Cursor.TryDecode(query.Cursor, out var after))
        {
            // Row-value comparison, translated to ("Name", "Id") > (@name, @id): uses the index, no OFFSET scan.
            products = products.Where(p =>
                EF.Functions.GreaterThan(ValueTuple.Create(p.Name, p.Id), ValueTuple.Create(after.Name, after.Id)));
        }

        // One extra row tells whether there is a next page without a COUNT(*).
        var page = await products
            .OrderBy(p => p.Name).ThenBy(p => p.Id)
            .Take(limit + 1)
            .Select(p => new ProductSummary(p.Id, p.Name, p.Price, settings.Currency, p.CategoryId))
            .ToListAsync(cancellationToken);

        var hasMore = page.Count > limit;
        var items = hasMore ? page[..limit] : page;
        var nextCursor = hasMore ? Cursor.Encode(items[^1].Name, items[^1].Id) : null;

        return TypedResults.Ok(new Response(items, nextCursor));
    }

    internal readonly record struct Cursor(string Name, Guid Id)
    {
        private const char Separator = '\n';

        public static string Encode(string name, Guid id) =>
            Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{name}{Separator}{id:N}"));

        public static bool TryDecode(string value, out Cursor cursor)
        {
            cursor = default;
            if (value.Length > 2 * Product.NameMaxLength)
            {
                return false;
            }

            try
            {
                var text = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(value));
                var separatorIndex = text.LastIndexOf(Separator);
                if (separatorIndex < 0 || !Guid.TryParseExact(text[(separatorIndex + 1)..], "N", out var id))
                {
                    return false;
                }

                cursor = new Cursor(text[..separatorIndex], id);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
