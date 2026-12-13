using System.Net;
using System.Net.Http.Json;
using Inventory.Api.Data;
using Inventory.Api.Domain;
using Inventory.Api.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Storefront.Contracts.Events;
using Storefront.Testing;
using Wolverine;
using Wolverine.Tracking;

namespace Inventory.Api.Tests;

public sealed class StockLedgerTests(InventoryFactory factory) : IClassFixture<InventoryFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reserves_all_lines_or_none()
    {
        var plenty = await NewProductAsync();
        var scarce = await NewProductAsync();
        var orderId = Guid.NewGuid();

        var session = await factory.Host.InvokeMessageAndWaitAsync(
            new OrderSubmitted(orderId, [new OrderItem(plenty, 3), new OrderItem(scarce, 11)], DateTimeOffset.UtcNow));

        session.Sent.SingleMessage<StockReservationFailed>().Reason.ShouldContain(scarce.ToString());
        (await StockAsync(plenty)).Reserved.ShouldBe(0);
        (await StockAsync(scarce)).Reserved.ShouldBe(0);
    }

    [Fact]
    public async Task Redelivered_order_is_reserved_once()
    {
        var product = await NewProductAsync();
        var order = new OrderSubmitted(Guid.NewGuid(), [new OrderItem(product, 4)], DateTimeOffset.UtcNow);

        await factory.Host.InvokeMessageAndWaitAsync(order);
        var second = await factory.Host.InvokeMessageAndWaitAsync(order);

        second.Sent.SingleMessage<StockReserved>().OrderId.ShouldBe(order.OrderId);
        (await StockAsync(product)).Reserved.ShouldBe(4);
    }

    [Fact]
    public async Task Concurrent_orders_never_oversell()
    {
        var product = await NewProductAsync();
        var ledger = factory.Services.GetRequiredService<StockLedger>();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            ledger.ReserveAsync(Guid.NewGuid(), [new OrderItem(product, 1)], Ct)));

        var stock = await StockAsync(product);
        stock.Reserved.ShouldBe(10);
        stock.Available.ShouldBe(0);
        (await CountReservationsAsync(product)).ShouldBe(10);
    }

    [Fact]
    public async Task Payment_turns_the_hold_into_a_write_off_and_cancellation_restocks()
    {
        var product = await NewProductAsync();
        var orderId = Guid.NewGuid();
        await factory.Host.InvokeMessageAndWaitAsync(new OrderSubmitted(orderId, [new OrderItem(product, 2)], DateTimeOffset.UtcNow));

        await factory.Host.InvokeMessageAndWaitAsync(new OrderPaid(orderId, DateTimeOffset.UtcNow));
        var afterPayment = await StockAsync(product);
        await factory.Host.InvokeMessageAndWaitAsync(new OrderCancelled(orderId, "Returned", DateTimeOffset.UtcNow));
        var afterCancel = await StockAsync(product);

        (afterPayment.OnHand, afterPayment.Reserved).ShouldBe((8, 0));
        (afterCancel.OnHand, afterCancel.Reserved).ShouldBe((10, 0));
    }

    [Fact]
    public async Task Overdue_reservations_are_released_and_announced()
    {
        var product = await NewProductAsync();
        var orderId = Guid.NewGuid();
        await factory.Host.InvokeMessageAndWaitAsync(new OrderSubmitted(orderId, [new OrderItem(product, 5)], DateTimeOffset.UtcNow));
        var ledger = factory.Services.GetRequiredService<StockLedger>();
        factory.Clock.Advance(TimeSpan.FromMinutes(16));

        var session = await factory.Host.TrackActivity().ExecuteAndWaitAsync(
            (Func<IMessageContext, Task>)(_ => ledger.ExpireDueAsync(batchSize: 100, Ct)));

        session.Sent.MessagesOf<StockReservationExpired>().ShouldContain(e => e.OrderId == orderId);
        (await StockAsync(product)).Reserved.ShouldBe(0);

        // A late OrderCancelled for the expired reservation must not release the stock a second time.
        await factory.Host.InvokeMessageAndWaitAsync(new OrderCancelled(orderId, "Expired", DateTimeOffset.UtcNow));
        (await StockAsync(product)).OnHand.ShouldBe(10);
    }

    [Fact]
    public async Task On_hand_cannot_drop_below_reserved()
    {
        var product = await NewProductAsync();
        await factory.Host.InvokeMessageAndWaitAsync(new OrderSubmitted(Guid.NewGuid(), [new OrderItem(product, 6)], DateTimeOffset.UtcNow));
        var admin = factory.CreateClient().As(TestUser.Admin());

        var rejected = await admin.PutAsJsonAsync($"/api/inventory/{product}", new StockEndpoints.SetOnHandRequest(5), Ct);
        var accepted = await admin.PutAsJsonAsync($"/api/inventory/{product}", new StockEndpoints.SetOnHandRequest(50), Ct);

        rejected.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await accepted.Content.ReadFromJsonAsync<StockEndpoints.StockResponse>(Ct))!.Available.ShouldBe(44);
    }

    private async Task<Guid> NewProductAsync()
    {
        var productId = Guid.NewGuid();
        await factory.Host.InvokeMessageAndWaitAsync(new ProductCreated(productId, "Widget", DateTimeOffset.UtcNow));
        return productId;
    }

    private async Task<StockItem> StockAsync(Guid productId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().StockItems.AsNoTracking().SingleAsync(s => s.ProductId == productId, Ct);
    }

    private async Task<int> CountReservationsAsync(Guid productId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var reservations = await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().Reservations.AsNoTracking().ToListAsync(Ct);
        return reservations.Count(r => r.Status == ReservationStatus.Active && r.Lines.Any(l => l.ProductId == productId));
    }
}
