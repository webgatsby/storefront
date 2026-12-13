using System.Net.Http.Json;
using Catalog.Api.Features.Categories;
using Catalog.Api.Features.Products;
using Grpc.Core;
using Grpc.Net.Client;
using Storefront.Contracts.Grpc.Catalog;
using Storefront.Testing;

namespace Catalog.Api.Tests;

public sealed class ProductPricingTests(CatalogFactory factory) : IClassFixture<CatalogFactory>
{
    [Fact]
    public async Task Returns_current_price_and_availability_without_floating_point_loss()
    {
        var admin = factory.CreateClient().As(TestUser.Admin());
        var category = await (await admin.PostAsJsonAsync("/api/catalog/categories", new CreateCategory.Request("Grpc", $"g-{Guid.NewGuid():N}"[..20]), TestContext.Current.CancellationToken))
            .Content.ReadFromJsonAsync<CreateCategory.Response>(TestContext.Current.CancellationToken);
        var product = await (await admin.PostAsJsonAsync("/api/catalog/products", new CreateProduct.Request("Precise", string.Empty, 1234.56m, category!.Id), TestContext.Current.CancellationToken))
            .Content.ReadFromJsonAsync<CreateProduct.Response>(TestContext.Current.CancellationToken);

        using var channel = GrpcChannel.ForAddress(factory.Server.BaseAddress, new GrpcChannelOptions { HttpHandler = factory.Server.CreateHandler() });
        var client = new ProductPricing.ProductPricingClient(channel);
        var request = new GetProductsRequest();
        request.ProductIds.Add(product!.Id.ToString());
        request.ProductIds.Add(Guid.NewGuid().ToString());

        var response = await client.GetProductsAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        var snapshot = response.Products.ShouldHaveSingleItem();
        snapshot.Price.ToDecimal().ShouldBe(1234.56m);
        snapshot.Currency.ShouldBe("USD");
        snapshot.IsAvailable.ShouldBeTrue();
    }

    [Fact]
    public async Task Rejects_malformed_ids()
    {
        using var channel = GrpcChannel.ForAddress(factory.Server.BaseAddress, new GrpcChannelOptions { HttpHandler = factory.Server.CreateHandler() });
        var request = new GetProductsRequest();
        request.ProductIds.Add("not-a-guid");

        var ex = await Should.ThrowAsync<RpcException>(() =>
            new ProductPricing.ProductPricingClient(channel).GetProductsAsync(request, cancellationToken: TestContext.Current.CancellationToken).ResponseAsync);

        ex.StatusCode.ShouldBe(StatusCode.InvalidArgument);
    }
}
