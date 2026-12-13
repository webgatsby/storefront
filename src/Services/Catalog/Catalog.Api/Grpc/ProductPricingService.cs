using Catalog.Api.Data;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Storefront.Contracts.Grpc.Catalog;

namespace Catalog.Api.Grpc;

/// <summary>
/// Internal API: other services ask Catalog for the current price instead of trusting the client.
/// Not routed through the gateway.
/// </summary>
public sealed class ProductPricingService(CatalogDbContext db, CatalogSettings settings) : ProductPricing.ProductPricingBase
{
    private const int MaxProductsPerRequest = 100;

    public override async Task<GetProductsResponse> GetProducts(GetProductsRequest request, ServerCallContext context)
    {
        if (request.ProductIds.Count > MaxProductsPerRequest)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"At most {MaxProductsPerRequest} products per request."));
        }

        var ids = new List<Guid>(request.ProductIds.Count);
        foreach (var raw in request.ProductIds)
        {
            if (!Guid.TryParse(raw, out var id))
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, $"'{raw}' is not a valid product id."));
            }

            ids.Add(id);
        }

        var products = await db.Products
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.Price, p.IsActive })
            .ToListAsync(context.CancellationToken);

        var response = new GetProductsResponse();
        response.Products.AddRange(products.Select(p => new ProductSnapshot
        {
            Id = p.Id.ToString(),
            Name = p.Name,
            Price = DecimalValue.FromDecimal(p.Price),
            Currency = settings.Currency,
            IsAvailable = p.IsActive,
        }));

        return response;
    }
}
