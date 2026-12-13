using Ordering.Domain.Abstractions;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using Storefront.Contracts.Events;

namespace Ordering.Application.Orders;

/// <summary>
/// Translates internal domain events into the public contract. Keeping this explicit means the domain
/// model can be refactored freely without breaking other services.
/// </summary>
public static class IntegrationEventMapper
{
    public static IReadOnlyCollection<object> Map(Order order, IEnumerable<IDomainEvent> domainEvents, DateTimeOffset now)
    {
        var events = new List<object>();
        foreach (var domainEvent in domainEvents)
        {
            switch (domainEvent)
            {
                case OrderSubmittedDomainEvent:
                    events.Add(new OrderSubmitted(order.Id, [.. order.Lines.Select(l => new OrderItem(l.ProductId, l.Quantity))], now));
                    events.Add(StatusChanged(order, now));
                    break;

                case OrderStockReservedDomainEvent:
                    events.Add(new PaymentRequested(order.Id, order.BuyerId, order.Total.Amount, order.Total.Currency, now));
                    break;

                case OrderPaidDomainEvent:
                    events.Add(new OrderPaid(order.Id, now));
                    events.Add(StatusChanged(order, now));
                    break;

                case OrderCancelledDomainEvent cancelled:
                    events.Add(new OrderCancelled(order.Id, cancelled.Reason, now));
                    events.Add(StatusChanged(order, now));
                    break;

                case OrderShippedDomainEvent or OrderCompletedDomainEvent:
                    events.Add(StatusChanged(order, now));
                    break;

                case RefundRequiredDomainEvent refund:
                    events.Add(new RefundRequested(order.Id, refund.PaymentId, refund.Reason, now));
                    break;

                case ReservationReleaseRequiredDomainEvent:
                    events.Add(new OrderCancelled(order.Id, order.CancellationReason ?? "Order cancelled.", now));
                    break;

                default:
                    throw new InvalidOperationException($"No integration mapping for {domainEvent.GetType().Name}.");
            }
        }

        return events;
    }

    private static OrderStatusChanged StatusChanged(Order order, DateTimeOffset now) =>
        new(order.Id, order.BuyerId, order.BuyerEmail, order.Status.ToString(), order.Total.Amount, order.Total.Currency, order.CancellationReason, now);
}
