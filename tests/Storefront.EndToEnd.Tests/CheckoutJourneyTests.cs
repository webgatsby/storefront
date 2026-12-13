using System.Net;
using System.Net.Http.Json;

[assembly: AssemblyFixture(typeof(Storefront.EndToEnd.Tests.StorefrontAppFixture))]

namespace Storefront.EndToEnd.Tests;

[Trait("Category", "EndToEnd")]
public sealed class CheckoutJourneyTests(StorefrontAppFixture app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Customer_buys_a_product_and_the_order_ends_up_paid()
    {
        var customer = await app.GatewayAsAsync("alice", Ct);
        var product = await FindProductAsync("keyboard");

        (await customer.PutAsJsonAsync($"/api/basket/items/{product}", new { quantity = 1 }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var orderId = await CheckoutAsync(customer);

        var status = await WaitForTerminalStatusAsync(customer, orderId);

        status.ShouldBe("Paid");
    }

    [Fact]
    public async Task Declined_payment_cancels_the_order_and_returns_the_stock()
    {
        var customer = await app.GatewayAsAsync("bob", Ct);
        var admin = await app.GatewayAsAsync("manager", Ct);
        var product = await FindProductAsync("ultrawide");
        var before = await admin.GetFromJsonAsync<Stock>($"/api/inventory/{product}", Ct);

        // 2 x 599 exceeds the simulated card limit of 1000.
        (await customer.PutAsJsonAsync($"/api/basket/items/{product}", new { quantity = 2 }, Ct)).EnsureSuccessStatusCode();
        var orderId = await CheckoutAsync(customer);

        (await WaitForTerminalStatusAsync(customer, orderId)).ShouldBe("Cancelled");
        await WaitUntilAsync(async () => (await admin.GetFromJsonAsync<Stock>($"/api/inventory/{product}", Ct))!.Available == before!.Available);
    }

    [Fact]
    public async Task Anonymous_callers_can_browse_but_not_buy()
    {
        var anonymous = app.Gateway();

        (await anonymous.GetAsync("/api/catalog/products", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await anonymous.GetAsync("/api/basket/", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<Guid> FindProductAsync(string search)
    {
        var page = await app.Gateway().GetFromJsonAsync<ProductPage>($"/api/catalog/products?search={search}", Ct);
        return page!.Items[0].Id;
    }

    private static async Task<Guid> CheckoutAsync(HttpClient customer)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/basket/checkout")
        {
            Content = JsonContent.Create(new { recipient = "E2E", street = "1 Test St", city = "Testville", postalCode = "00000", country = "US" }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var response = await customer.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return (await response.Content.ReadFromJsonAsync<CheckoutResponse>(Ct))!.OrderId;
    }

    private static async Task<string> WaitForTerminalStatusAsync(HttpClient customer, Guid orderId)
    {
        string? status = null;
        await WaitUntilAsync(async () =>
        {
            var response = await customer.GetAsync($"/api/orders/{orderId}", Ct);
            status = response.IsSuccessStatusCode ? (await response.Content.ReadFromJsonAsync<Order>(Ct))!.Status : null;
            return status is "Paid" or "Cancelled";
        });

        return status!;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Condition was not met in time.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        }
    }

    private sealed record ProductPage(List<ProductItem> Items);

    private sealed record ProductItem(Guid Id, string Name);

    private sealed record CheckoutResponse(Guid OrderId);

    private sealed record Order(Guid Id, string Status);

    private sealed record Stock(Guid ProductId, int OnHand, int Reserved, int Available);
}
