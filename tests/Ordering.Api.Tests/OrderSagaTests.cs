using System.Net;
using System.Net.Http.Json;
using Ordering.Application.Orders.Queries;
using Storefront.Contracts.Events;
using Storefront.Testing;
using Wolverine;
using Wolverine.Tracking;

namespace Ordering.Api.Tests;

public sealed class OrderSagaTests(OrderingFactory factory) : IClassFixture<OrderingFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Checkout_creates_an_order_and_asks_inventory_to_reserve()
    {
        var buyer = TestUser.Customer();
        var checkout = Checkout(buyer, (19.99m, 2), (5m, 1));

        var session = await factory.Host.InvokeMessageAndWaitAsync(checkout);

        var submitted = session.Sent.SingleMessage<OrderSubmitted>();
        submitted.OrderId.ShouldBe(checkout.CheckoutId);
        submitted.Items.Sum(i => i.Quantity).ShouldBe(3);
        session.Sent.SingleMessage<OrderStatusChanged>().Status.ShouldBe("Submitted");

        var order = await GetOrderAsync(buyer, checkout.CheckoutId);
        order.Status.ShouldBe("Submitted");
        order.Total.ShouldBe(44.98m);
        order.Lines.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_redelivered_checkout_does_not_create_a_second_order()
    {
        var checkout = Checkout(TestUser.Customer(), (10m, 1));
        await factory.Host.InvokeMessageAndWaitAsync(checkout);

        var session = await factory.Host.InvokeMessageAndWaitAsync(checkout);

        session.Sent.MessagesOf<OrderSubmitted>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Successful_reservation_and_payment_lead_to_a_paid_order()
    {
        var buyer = TestUser.Customer();
        var checkout = Checkout(buyer, (100m, 1));
        await factory.Host.InvokeMessageAndWaitAsync(checkout);

        var reserved = await factory.Host.InvokeMessageAndWaitAsync(new StockReserved(checkout.CheckoutId, DateTimeOffset.UtcNow.AddMinutes(15), DateTimeOffset.UtcNow));
        var paymentRequest = reserved.Sent.SingleMessage<PaymentRequested>();
        paymentRequest.Amount.ShouldBe(100m);

        var paid = await factory.Host.InvokeMessageAndWaitAsync(new PaymentSucceeded(checkout.CheckoutId, Guid.NewGuid(), 100m, "USD", DateTimeOffset.UtcNow));
        paid.Sent.SingleMessage<OrderPaid>().OrderId.ShouldBe(checkout.CheckoutId);

        (await GetOrderAsync(buyer, checkout.CheckoutId)).Status.ShouldBe("Paid");
    }

    [Fact]
    public async Task Failed_payment_cancels_the_order_and_releases_stock()
    {
        var buyer = TestUser.Customer();
        var checkout = Checkout(buyer, (100m, 1));
        await factory.Host.InvokeMessageAndWaitAsync(checkout);
        await factory.Host.InvokeMessageAndWaitAsync(new StockReserved(checkout.CheckoutId, DateTimeOffset.UtcNow.AddMinutes(15), DateTimeOffset.UtcNow));

        var session = await factory.Host.InvokeMessageAndWaitAsync(new PaymentFailed(checkout.CheckoutId, "Card declined", DateTimeOffset.UtcNow));

        session.Sent.SingleMessage<OrderCancelled>().Reason.ShouldContain("Card declined");
        var order = await GetOrderAsync(buyer, checkout.CheckoutId);
        order.Status.ShouldBe("Cancelled");
        order.CancellationReason!.ShouldContain("Card declined");
    }

    [Fact]
    public async Task Payment_after_reservation_expiry_is_refunded()
    {
        var checkout = Checkout(TestUser.Customer(), (30m, 1));
        await factory.Host.InvokeMessageAndWaitAsync(checkout);
        await factory.Host.InvokeMessageAndWaitAsync(new StockReserved(checkout.CheckoutId, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        await factory.Host.InvokeMessageAndWaitAsync(new StockReservationExpired(checkout.CheckoutId, DateTimeOffset.UtcNow));
        var paymentId = Guid.NewGuid();

        var session = await factory.Host.InvokeMessageAndWaitAsync(new PaymentSucceeded(checkout.CheckoutId, paymentId, 30m, "USD", DateTimeOffset.UtcNow));

        session.Sent.SingleMessage<RefundRequested>().PaymentId.ShouldBe(paymentId);
        session.Sent.MessagesOf<OrderPaid>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Buyer_can_cancel_a_paid_order_which_triggers_refund_and_restock()
    {
        var buyer = TestUser.Customer();
        var checkout = Checkout(buyer, (50m, 1));
        var paymentId = Guid.NewGuid();
        await factory.Host.InvokeMessageAndWaitAsync(checkout);
        await factory.Host.InvokeMessageAndWaitAsync(new StockReserved(checkout.CheckoutId, DateTimeOffset.UtcNow.AddMinutes(15), DateTimeOffset.UtcNow));
        await factory.Host.InvokeMessageAndWaitAsync(new PaymentSucceeded(checkout.CheckoutId, paymentId, 50m, "USD", DateTimeOffset.UtcNow));
        var client = factory.CreateClient().As(buyer);
        HttpResponseMessage? response = null;

        var session = await factory.Host.TrackActivity().ExecuteAndWaitAsync((Func<IMessageContext, Task>)(async _ =>
            response = await client.PostAsJsonAsync($"/api/orders/{checkout.CheckoutId}/cancel", new { reason = "Found it cheaper" }, Ct)));

        response!.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        session.Sent.SingleMessage<OrderCancelled>();
        session.Sent.SingleMessage<RefundRequested>().PaymentId.ShouldBe(paymentId);
    }

    [Fact]
    public async Task Orders_are_private_to_their_buyer()
    {
        var owner = TestUser.Customer();
        var checkout = Checkout(owner, (10m, 1));
        await factory.Host.InvokeMessageAndWaitAsync(checkout);

        var stranger = factory.CreateClient().As(TestUser.Customer());
        var admin = factory.CreateClient().As(TestUser.Admin());

        (await stranger.GetAsync($"/api/orders/{checkout.CheckoutId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await stranger.PostAsJsonAsync($"/api/orders/{checkout.CheckoutId}/cancel", new { }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.GetAsync($"/api/orders/{checkout.CheckoutId}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Only_admins_ship_and_only_paid_orders_can_be_shipped()
    {
        var buyer = TestUser.Customer();
        var checkout = Checkout(buyer, (10m, 1));
        await factory.Host.InvokeMessageAndWaitAsync(checkout);

        (await factory.CreateClient().As(buyer).PostAsync($"/api/orders/{checkout.CheckoutId}/ship", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await factory.CreateClient().As(TestUser.Admin()).PostAsync($"/api/orders/{checkout.CheckoutId}/ship", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task My_orders_are_listed_newest_first_with_keyset_paging()
    {
        var buyer = TestUser.Customer();
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            var checkout = Checkout(buyer, (i + 1m, 1));
            await factory.Host.InvokeMessageAndWaitAsync(checkout);
            ids.Add(checkout.CheckoutId);
        }

        var client = factory.CreateClient().As(buyer);
        var first = await client.GetFromJsonAsync<OrderPage>("/api/orders?limit=3", Ct);
        var second = await client.GetFromJsonAsync<OrderPage>($"/api/orders?limit=3&cursor={first!.NextCursor}", Ct);

        first.Items.Count.ShouldBe(3);
        second!.Items.Count.ShouldBe(2);
        second.NextCursor.ShouldBeNull();
        first.Items.Concat(second.Items).Select(o => o.Id).ShouldBe(Enumerable.Reverse(ids));
    }

    private async Task<OrderDetails> GetOrderAsync(TestUser buyer, Guid orderId) =>
        (await factory.CreateClient().As(buyer).GetFromJsonAsync<OrderDetails>($"/api/orders/{orderId}", Ct))!;

    private static BasketCheckedOut Checkout(TestUser buyer, params (decimal Price, int Quantity)[] lines) =>
        new(
            Guid.CreateVersion7(),
            buyer.Id,
            buyer.Email,
            new ShippingAddress("Alice", "1 Main St", "Springfield", "12345", "US"),
            [.. lines.Select((l, i) => new CheckoutLine(Guid.NewGuid(), $"Product {i}", l.Price, "USD", l.Quantity))],
            DateTimeOffset.UtcNow);
}
