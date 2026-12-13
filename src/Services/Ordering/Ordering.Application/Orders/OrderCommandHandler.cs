using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using Ordering.Application.Abstractions;
using Ordering.Domain.Orders;
using Storefront.Common;

namespace Ordering.Application.Orders;

/// <summary>
/// Every command follows the same shape: load the aggregate, apply one transition, commit the
/// new state together with the resulting integration events.
/// </summary>
public sealed partial class OrderCommandHandler(
    IOrderRepository orders,
    IUnitOfWork unitOfWork,
    OrderingMetrics metrics,
    TimeProvider clock,
    ILogger<OrderCommandHandler> logger)
{
    public async Task<Result> PlaceAsync(PlaceOrder command, CancellationToken cancellationToken)
    {
        // The checkout id doubles as the order id, which makes redelivered checkouts harmless.
        if (await orders.ExistsAsync(command.OrderId, cancellationToken))
        {
            LogDuplicateCheckout(logger, command.OrderId);
            return Result.Success();
        }

        var now = clock.GetUtcNow();
        var order = Order.Submit(command.OrderId, command.BuyerId, command.BuyerEmail, command.ShippingAddress, command.Lines, now);
        if (order.IsFailure)
        {
            return order.Error;
        }

        orders.Add(order.Value);
        await CommitAsync(order.Value, now, cancellationToken);
        metrics.OrderSubmitted(order.Value.Total);
        return Result.Success();
    }

    public Task<Result> ConfirmStockReservationAsync(Guid orderId, CancellationToken cancellationToken) =>
        ApplyAsync(orderId, requester: null, (order, now) => order.ConfirmStockReservation(now), cancellationToken);

    public Task<Result> RejectStockReservationAsync(Guid orderId, string reason, CancellationToken cancellationToken) =>
        ApplyAsync(orderId, requester: null, (order, now) => order.RejectStockReservation(reason, now), cancellationToken);

    public Task<Result> ExpireStockReservationAsync(Guid orderId, CancellationToken cancellationToken) =>
        ApplyAsync(orderId, requester: null, (order, now) => order.ExpireStockReservation(now), cancellationToken);

    public Task<Result> RecordPaymentAsync(Guid orderId, Guid paymentId, CancellationToken cancellationToken) =>
        ApplyAsync(orderId, requester: null, (order, now) => order.RecordPayment(paymentId, now), cancellationToken);

    public Task<Result> RejectPaymentAsync(Guid orderId, string reason, CancellationToken cancellationToken) =>
        ApplyAsync(orderId, requester: null, (order, now) => order.RejectPayment(reason, now), cancellationToken);

    public Task<Result> CancelAsync(Guid orderId, Requester requester, string reason, CancellationToken cancellationToken) =>
        ApplyAsync(orderId, requester, (order, now) => order.Cancel(reason, now), cancellationToken);

    public Task<Result> ShipAsync(Guid orderId, CancellationToken cancellationToken) =>
        ApplyAsync(orderId, requester: null, (order, now) => order.Ship(now), cancellationToken);

    public Task<Result> CompleteAsync(Guid orderId, CancellationToken cancellationToken) =>
        ApplyAsync(orderId, requester: null, (order, now) => order.Complete(now), cancellationToken);

    private async Task<Result> ApplyAsync(
        Guid orderId,
        Requester? requester,
        Func<Order, DateTimeOffset, Result> transition,
        CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(orderId, cancellationToken);

        // Hide the existence of other buyers' orders: answer "not found", not "forbidden".
        if (order is null || (requester is not null && !requester.CanAccess(order.BuyerId)))
        {
            return OrderErrors.NotFound(orderId);
        }

        var previousStatus = order.Status;
        var now = clock.GetUtcNow();
        var result = transition(order, now);
        if (result.IsFailure || order.DomainEvents.Count == 0)
        {
            return result;
        }

        await CommitAsync(order, now, cancellationToken);
        metrics.StatusChanged(previousStatus, order.Status);
        return result;
    }

    private Task CommitAsync(Order order, DateTimeOffset now, CancellationToken cancellationToken) =>
        unitOfWork.CommitAsync(IntegrationEventMapper.Map(order, order.DequeueDomainEvents(), now), cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Checkout {OrderId} was already turned into an order; ignoring the duplicate")]
    private static partial void LogDuplicateCheckout(ILogger logger, Guid orderId);
}

public sealed class OrderingMetrics : IDisposable
{
    private readonly Meter _meter;
    private readonly Counter<long> _submitted;
    private readonly Counter<long> _transitions;
    private readonly Histogram<double> _orderValue;

    public OrderingMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create("Storefront");
        _submitted = _meter.CreateCounter<long>("storefront.orders.submitted", description: "Orders accepted from checkout.");
        _transitions = _meter.CreateCounter<long>("storefront.orders.transitions", description: "Order status transitions.");
        _orderValue = _meter.CreateHistogram<double>("storefront.orders.value", description: "Total value of submitted orders.");
    }

    public void OrderSubmitted(Money total)
    {
        _submitted.Add(1, new KeyValuePair<string, object?>("currency", total.Currency));
        _orderValue.Record((double)total.Amount, new KeyValuePair<string, object?>("currency", total.Currency));
    }

    public void StatusChanged(OrderStatus from, OrderStatus to)
    {
        if (from != to)
        {
            _transitions.Add(1, new("from", from.ToString()), new("to", to.ToString()));
        }
    }

    public void Dispose() => _meter.Dispose();
}
