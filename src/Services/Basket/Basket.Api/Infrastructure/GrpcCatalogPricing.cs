using Basket.Api.Domain;
using Grpc.Core;
using Storefront.Common;
using Storefront.Contracts.Grpc.Catalog;

namespace Basket.Api.Infrastructure;

internal sealed partial class GrpcCatalogPricing(
    ProductPricing.ProductPricingClient client,
    ILogger<GrpcCatalogPricing> logger) : ICatalogPricing
{
    public async Task<Result<IReadOnlyDictionary<Guid, PricedProduct>>> GetProductsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return Result.Success<IReadOnlyDictionary<Guid, PricedProduct>>(new Dictionary<Guid, PricedProduct>());
        }

        var request = new GetProductsRequest();
        request.ProductIds.AddRange(ids.Select(id => id.ToString()));

        try
        {
            var response = await client.GetProductsAsync(request, cancellationToken: cancellationToken);
            IReadOnlyDictionary<Guid, PricedProduct> products = response.Products.ToDictionary(
                p => Guid.Parse(p.Id),
                p => new PricedProduct(Guid.Parse(p.Id), p.Name, p.Price.ToDecimal(), p.Currency, p.IsAvailable));

            return Result.Success(products);
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.Unavailable or StatusCode.DeadlineExceeded or StatusCode.Internal)
        {
            // The resilience pipeline has already retried; degrade with a clear error instead of a 500.
            LogCatalogUnavailable(logger, ex, ex.StatusCode);
            return Result.Failure<IReadOnlyDictionary<Guid, PricedProduct>>(BasketErrors.CatalogUnavailable);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Catalog pricing call failed with {StatusCode}")]
    private static partial void LogCatalogUnavailable(ILogger logger, Exception exception, StatusCode statusCode);
}
