using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using static Ordering.Domain.Tests.OrderBuilder;

namespace Ordering.Domain.Tests;

public sealed class OrderLifecycleTests
{
    [Fact]
    public void Happy_path_goes_submitted_reserved_paid_shipped_completed()
    {
        var order = Submitted();
        var paymentId = Guid.NewGuid();

        order.ConfirmStockReservation(Now).IsSuccess.ShouldBeTrue();
        order.RecordPayment(paymentId, Now).IsSuccess.ShouldBeTrue();
        order.Ship(Now).IsSuccess.ShouldBeTrue();
        order.Complete(Now).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.Completed);
        order.PaymentId.ShouldBe(paymentId);
        order.DomainEvents.Select(e => e.GetType()).ShouldBe(
        [
            typeof(OrderStockReservedDomainEvent),
            typeof(OrderPaidDomainEvent),
            typeof(OrderShippedDomainEvent),
            typeof(OrderCompletedDomainEvent),
        ]);
    }

    [Fact]
    public void Redelivered_events_are_no_ops()
    {
        var order = Paid();

        order.ConfirmStockReservation(Now).IsSuccess.ShouldBeTrue();
        order.RecordPayment(order.PaymentId!.Value, Now).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.Paid);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Stock_rejection_cancels_a_submitted_order()
    {
        var order = Submitted();

        order.RejectStockReservation("no keyboards", Now);

        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.CancellationReason!.ShouldContain("no keyboards");
        order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<OrderCancelledDomainEvent>();
    }

    [Fact]
    public void Payment_failure_cancels_the_order()
    {
        var order = StockReserved();

        order.RejectPayment("card declined", Now);

        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<OrderCancelledDomainEvent>();
    }

    [Fact]
    public void Reservation_expiry_cancels_an_unpaid_order_but_not_a_paid_one()
    {
        var unpaid = StockReserved();
        var paid = Paid();

        unpaid.ExpireStockReservation(Now);
        paid.ExpireStockReservation(Now);

        unpaid.Status.ShouldBe(OrderStatus.Cancelled);
        paid.Status.ShouldBe(OrderStatus.Paid);
        paid.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Payment_arriving_after_cancellation_requires_a_refund()
    {
        var order = StockReserved();
        order.ExpireStockReservation(Now);
        order.DequeueDomainEvents();
        var paymentId = Guid.NewGuid();

        order.RecordPayment(paymentId, Now).IsSuccess.ShouldBeTrue();

        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<RefundRequiredDomainEvent>().PaymentId.ShouldBe(paymentId);

        // The same late payment delivered again must not trigger a second refund.
        order.DequeueDomainEvents();
        order.RecordPayment(paymentId, Now);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Reservation_confirmed_after_cancellation_asks_to_release_the_stock()
    {
        var order = Submitted();
        order.Cancel("changed my mind", Now);
        order.DequeueDomainEvents();

        order.ConfirmStockReservation(Now);

        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<ReservationReleaseRequiredDomainEvent>();
    }

    [Fact]
    public void Cancelling_a_paid_order_requests_a_refund()
    {
        var paymentId = Guid.NewGuid();
        var order = Paid(paymentId);

        order.Cancel("customer request", Now).IsSuccess.ShouldBeTrue();

        order.DomainEvents.Select(e => e.GetType()).ShouldBe([typeof(OrderCancelledDomainEvent), typeof(RefundRequiredDomainEvent)]);
        order.DomainEvents.OfType<RefundRequiredDomainEvent>().Single().PaymentId.ShouldBe(paymentId);
    }

    [Fact]
    public void Shipped_orders_cannot_be_cancelled()
    {
        var order = Paid();
        order.Ship(Now);

        var result = order.Cancel("too late", Now);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("ordering.invalid_transition");
        order.Status.ShouldBe(OrderStatus.Shipped);
    }

    [Theory]
    [InlineData(OrderStatus.Submitted)]
    [InlineData(OrderStatus.StockReserved)]
    public void Only_paid_orders_can_be_shipped(OrderStatus status)
    {
        var order = status == OrderStatus.Submitted ? Submitted() : StockReserved();

        order.Ship(Now).IsFailure.ShouldBeTrue();
        order.Status.ShouldBe(status);
    }

    [Fact]
    public void Payment_for_a_submitted_order_is_rejected()
    {
        var order = Submitted();

        order.RecordPayment(Guid.NewGuid(), Now).IsFailure.ShouldBeTrue();
        order.Status.ShouldBe(OrderStatus.Submitted);
    }
}
