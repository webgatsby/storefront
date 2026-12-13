using Inventory.Api.Domain;
using Storefront.Contracts.Events;

namespace Inventory.Api.Messaging;

public static class InventoryMessageHandler
{
    public static Task Handle(ProductCreated message, StockLedger ledger, CancellationToken cancellationToken) =>
        ledger.RegisterProductAsync(message.ProductId, message.Name, cancellationToken);

    public static Task Handle(OrderSubmitted message, StockLedger ledger, CancellationToken cancellationToken) =>
        ledger.ReserveAsync(message.OrderId, message.Items, cancellationToken);

    public static Task Handle(OrderPaid message, StockLedger ledger, CancellationToken cancellationToken) =>
        ledger.ConfirmAsync(message.OrderId, cancellationToken);

    public static Task Handle(OrderCancelled message, StockLedger ledger, CancellationToken cancellationToken) =>
        ledger.ReleaseAsync(message.OrderId, cancellationToken);
}
