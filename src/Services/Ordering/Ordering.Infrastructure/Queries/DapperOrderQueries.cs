using System.Buffers.Binary;
using System.Buffers.Text;
using Dapper;
using Npgsql;
using Ordering.Application.Orders.Queries;

namespace Ordering.Infrastructure.Queries;

internal sealed class DapperOrderQueries(NpgsqlDataSource dataSource) : IOrderQueries
{
    private const string OrderSql = """
        SELECT o."Id", o."BuyerId", o."Status", o."TotalAmount", o."Currency", o."CancellationReason",
               o."ShipToRecipient", o."ShipToStreet", o."ShipToCity", o."ShipToPostalCode", o."ShipToCountry",
               o."CreatedAt", o."UpdatedAt"
        FROM ordering.orders o
        WHERE o."Id" = @OrderId;

        SELECT l."ProductId", l."ProductName", l."UnitPrice", l."Quantity"
        FROM ordering.order_lines l
        WHERE l."OrderId" = @OrderId
        ORDER BY l."ProductName";
        """;

    private const string ListSql = """
        SELECT o."Id", o."Status", o."TotalAmount", o."Currency", o."CreatedAt",
               (SELECT COALESCE(SUM(l."Quantity"), 0)::int FROM ordering.order_lines l WHERE l."OrderId" = o."Id") AS "ItemCount"
        FROM ordering.orders o
        WHERE o."BuyerId" = @BuyerId
          AND (@AfterCreatedAt::timestamptz IS NULL OR (o."CreatedAt", o."Id") < (@AfterCreatedAt::timestamptz, @AfterId))
        ORDER BY o."CreatedAt" DESC, o."Id" DESC
        LIMIT @Take;
        """;

    public async Task<OrderDetails?> GetAsync(Guid orderId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var grid = await connection.QueryMultipleAsync(
            new CommandDefinition(OrderSql, new { OrderId = orderId }, cancellationToken: cancellationToken));

        var order = await grid.ReadSingleOrDefaultAsync<OrderRow>();
        if (order is null)
        {
            return null;
        }

        var lines = (await grid.ReadAsync<LineRow>())
            .Select(l => new OrderLineDetails(l.ProductId, l.ProductName, l.UnitPrice, l.Quantity, l.UnitPrice * l.Quantity))
            .ToList();

        return new OrderDetails(
            order.Id,
            order.BuyerId,
            order.Status,
            order.TotalAmount,
            order.Currency.Trim(),
            order.CancellationReason,
            new OrderAddress(order.ShipToRecipient, order.ShipToStreet, order.ShipToCity, order.ShipToPostalCode, order.ShipToCountry.Trim()),
            lines,
            AsUtc(order.CreatedAt),
            AsUtc(order.UpdatedAt));
    }

    public async Task<OrderPage> ListForBuyerAsync(Guid buyerId, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var after = OrderCursor.TryDecode(cursor, out var decoded) ? decoded : (OrderCursor?)null;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = (await connection.QueryAsync<SummaryRow>(new CommandDefinition(
            ListSql,
            new
            {
                BuyerId = buyerId,
                AfterCreatedAt = after?.CreatedAt,
                AfterId = after?.Id ?? Guid.Empty,
                Take = limit + 1,
            },
            cancellationToken: cancellationToken))).ToList();

        var hasMore = rows.Count > limit;
        var page = hasMore ? rows[..limit] : rows;
        var items = page
            .Select(r => new OrderSummary(r.Id, r.Status, r.TotalAmount, r.Currency.Trim(), r.ItemCount, AsUtc(r.CreatedAt)))
            .ToList();
        var next = hasMore ? new OrderCursor(page[^1].CreatedAt, page[^1].Id).Encode() : null;

        return new OrderPage(items, next);
    }

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    // Npgsql materialises timestamptz as DateTime (UTC), so rows are read into DateTime and converted once.
    private sealed record OrderRow(
        Guid Id,
        Guid BuyerId,
        string Status,
        decimal TotalAmount,
        string Currency,
        string? CancellationReason,
        string ShipToRecipient,
        string ShipToStreet,
        string ShipToCity,
        string ShipToPostalCode,
        string ShipToCountry,
        DateTime CreatedAt,
        DateTime UpdatedAt);

    private sealed record LineRow(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity);

    private sealed record SummaryRow(Guid Id, string Status, decimal TotalAmount, string Currency, DateTime CreatedAt, int ItemCount);

    private readonly record struct OrderCursor(DateTime CreatedAt, Guid Id)
    {
        private const int Size = sizeof(long) + 16;

        public string Encode()
        {
            Span<byte> buffer = stackalloc byte[Size];
            BinaryPrimitives.WriteInt64BigEndian(buffer, CreatedAt.Ticks);
            Id.TryWriteBytes(buffer[sizeof(long)..]);
            return Base64Url.EncodeToString(buffer);
        }

        public static bool TryDecode(string? value, out OrderCursor cursor)
        {
            cursor = default;
            Span<byte> buffer = stackalloc byte[Size];
            if (string.IsNullOrEmpty(value)
                || !Base64Url.TryDecodeFromChars(value, buffer, out var written)
                || written != Size)
            {
                return false;
            }

            var ticks = BinaryPrimitives.ReadInt64BigEndian(buffer);
            if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks)
            {
                return false;
            }

            cursor = new OrderCursor(new DateTime(ticks, DateTimeKind.Utc), new Guid(buffer[sizeof(long)..]));
            return true;
        }
    }
}
