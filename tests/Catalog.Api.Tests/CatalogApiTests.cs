using System.Net;
using System.Net.Http.Json;
using Catalog.Api.Features.Categories;
using Catalog.Api.Features.Products;
using Storefront.Contracts.Events;
using Storefront.Testing;
using Wolverine;
using Wolverine.Tracking;

namespace Catalog.Api.Tests;

public sealed class CatalogApiTests(CatalogFactory factory) : IClassFixture<CatalogFactory>
{
    private readonly HttpClient _anonymous = factory.CreateClient();
    private readonly HttpClient _admin = factory.CreateClient().As(TestUser.Admin());

    [Fact]
    public async Task Creating_a_product_publishes_ProductCreated_through_the_outbox()
    {
        var categoryId = await CreateCategoryAsync();
        HttpResponseMessage? response = null;

        var session = await factory.Host
            .TrackActivity()
            .ExecuteAndWaitAsync((Func<IMessageContext, Task>)(async _ => response = await _admin.PostAsJsonAsync(
                "/api/catalog/products",
                new CreateProduct.Request("Trackball", "Thumb-operated", 59.90m, categoryId),
                TestContext.Current.CancellationToken)));

        response!.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<CreateProduct.Response>(TestContext.Current.CancellationToken);
        session.Sent.SingleMessage<ProductCreated>().ProductId.ShouldBe(created!.Id);
    }

    [Fact]
    public async Task Keyset_pagination_walks_every_product_exactly_once_in_name_order()
    {
        var categoryId = await CreateCategoryAsync();
        var names = Enumerable.Range(1, 25).Select(i => $"Cable {i:D2}").ToList();
        foreach (var name in names.OrderBy(_ => Random.Shared.Next()))
        {
            (await _admin.PostAsJsonAsync("/api/catalog/products", new CreateProduct.Request(name, string.Empty, 5m, categoryId), TestContext.Current.CancellationToken))
                .EnsureSuccessStatusCode();
        }

        var seen = new List<string>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var url = $"/api/catalog/products?categoryId={categoryId}&limit=10" + (cursor is null ? string.Empty : $"&cursor={cursor}");
            var page = await _anonymous.GetFromJsonAsync<GetProducts.Response>(url, TestContext.Current.CancellationToken);
            seen.AddRange(page!.Items.Select(p => p.Name));
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null);

        pages.ShouldBe(3);
        seen.ShouldBe(names);
    }

    [Fact]
    public async Task Full_text_search_matches_words_in_the_description()
    {
        var categoryId = await CreateCategoryAsync();
        await _admin.PostAsJsonAsync("/api/catalog/products", new CreateProduct.Request("Model X", "Wireless ergonomic headset", 99m, categoryId), TestContext.Current.CancellationToken);
        await _admin.PostAsJsonAsync("/api/catalog/products", new CreateProduct.Request("Model Y", "Wired studio headphones", 79m, categoryId), TestContext.Current.CancellationToken);

        var page = await _anonymous.GetFromJsonAsync<GetProducts.Response>(
            $"/api/catalog/products?categoryId={categoryId}&search=ergonomic", TestContext.Current.CancellationToken);

        page!.Items.ShouldHaveSingleItem().Name.ShouldBe("Model X");
    }

    [Fact]
    public async Task Discontinued_products_disappear_from_listing_but_stay_addressable()
    {
        var categoryId = await CreateCategoryAsync();
        var created = await (await _admin.PostAsJsonAsync("/api/catalog/products", new CreateProduct.Request("Old mouse", string.Empty, 9m, categoryId), TestContext.Current.CancellationToken))
            .Content.ReadFromJsonAsync<CreateProduct.Response>(TestContext.Current.CancellationToken);

        (await _admin.DeleteAsync($"/api/catalog/products/{created!.Id}", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var page = await _anonymous.GetFromJsonAsync<GetProducts.Response>($"/api/catalog/products?categoryId={categoryId}", TestContext.Current.CancellationToken);
        page!.Items.ShouldBeEmpty();
        var details = await _anonymous.GetFromJsonAsync<GetProductById.Response>($"/api/catalog/products/{created.Id}", TestContext.Current.CancellationToken);
        details!.IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Only_admins_manage_the_catalog()
    {
        var request = new CreateProduct.Request("Hack", string.Empty, 1m, Guid.NewGuid());
        var customer = factory.CreateClient().As(TestUser.Customer());

        (await _anonymous.PostAsJsonAsync("/api/catalog/products", request, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await customer.PostAsJsonAsync("/api/catalog/products", request, TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("", 10)]
    [InlineData("Name", 0)]
    [InlineData("Name", 10.001)]
    public async Task Invalid_products_are_rejected_with_validation_problems(string name, decimal price)
    {
        var response = await _admin.PostAsJsonAsync("/api/catalog/products", new CreateProduct.Request(name, string.Empty, price, Guid.NewGuid()), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("errors");
    }

    [Fact]
    public async Task Malformed_cursor_is_a_bad_request() =>
        (await _anonymous.GetAsync("/api/catalog/products?cursor=%%%", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

    private async Task<Guid> CreateCategoryAsync()
    {
        var slug = $"c-{Guid.NewGuid():N}"[..20];
        var response = await _admin.PostAsJsonAsync("/api/catalog/categories", new CreateCategory.Request("Test", slug), TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreateCategory.Response>(TestContext.Current.CancellationToken))!.Id;
    }
}
