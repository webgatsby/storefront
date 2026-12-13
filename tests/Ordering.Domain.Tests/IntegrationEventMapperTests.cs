using Ordering.Application.Orders;
using Storefront.Contracts.Events;
using static Ordering.Domain.Tests.OrderBuilder;

namespace Ordering.Domain.Tests;

public sealed class IntegrationEventMapperTests
{
    [Fact]
    public void Submitted_order_publishes_reservation_request_and_status()
    {
        var order = Ordering.Domain.Orders.Order.Submit(Guid.NewGuid(), Guid.NewGuid(), "a@b.c", ShipTo, [Line(5m, 3)], Now).Value;

        var events = IntegrationEventMapper.Map(order, order.DequeueDomainEvents(), Now);

        var submitted = events.OfType<OrderSubmitted>().ShouldHaveSingleItem();
        submitted.Items.ShouldHaveSingleItem().Quantity.ShouldBe(3);
        events.OfType<OrderStatusChanged>().ShouldHaveSingleItem().Status.ShouldBe("Submitted");
    }

    [Fact]
    public void Reserved_stock_requests_payment_for_the_order_total()
    {
        var order = Submitted(Line(19.99m, 2));
        order.ConfirmStockReservation(Now);

        var payment = IntegrationEventMapper.Map(order, order.DequeueDomainEvents(), Now).OfType<PaymentRequested>().ShouldHaveSingleItem();

        payment.Amount.ShouldBe(39.98m);
        payment.Currency.ShouldBe("USD");
        payment.BuyerId.ShouldBe(order.BuyerId);
    }

    [Fact]
    public void Cancelling_a_paid_order_publishes_release_refund_and_status()
    {
        var order = Paid();
        order.Cancel("customer request", Now);

        var events = IntegrationEventMapper.Map(order, order.DequeueDomainEvents(), Now);

        events.Select(e => e.GetType()).ShouldBe([typeof(OrderCancelled), typeof(OrderStatusChanged), typeof(RefundRequested)], ignoreOrder: true);
    }
}
