using Inventory.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Storefront.Contracts.Events;
using Wolverine.EntityFrameworkCore;

namespace Inventory.Api.Domain;

/// <summary>
/// Transaction scripts over stock and reservations. Every operation runs in its own DI scope, so
/// a retry after an optimistic-concurrency conflict starts from a clean DbContext and an empty outbox
/// (no stale tracked entities, no duplicate events).
/// </summary>
public sealed partial class StockLedger(
    IServiceScopeFactory scopeFactory,
    IOptions<InventorySettings> settings,
    TimeProvider clock,
    ILogger<StockLedger> logger)
{
    private const int MaxAttempts = 5;

    public Task RegisterProductAsync(Guid productId, string name, CancellationToken cancellationToken) =>
        ExecuteAsync(async (outbox, ct) =>
        {
            if (await outbox.DbContext.StockItems.AnyAsync(s => s.ProductId == productId, ct))
            {
                return;
            }

            outbox.DbContext.StockItems.Add(StockItem.Create(productId, name, settings.Value.InitialStockForNewProducts));
            await outbox.SaveChangesAndFlushMessagesAsync(ct);
        }, cancellationToken);

    /// <summary>All-or-nothing: either every line is reserved or none is.</summary>
    public Task ReserveAsync(Guid orderId, IReadOnlyList<OrderItem> items, CancellationToken cancellationToken) =>
        ExecuteAsync(async (outbox, ct) =>
        {
            var db = outbox.DbContext;
            var now = clock.GetUtcNow();

            var existing = await db.Reservations.AsNoTracking().SingleOrDefaultAsync(r => r.OrderId == orderId, ct);
            if (existing is not null)
            {
                // Redelivered OrderSubmitted: repeat the answer, do not reserve twice.
                if (existing.Status == ReservationStatus.Active)
                {
                    await outbox.PublishAsync(new StockReserved(orderId, existing.ExpiresAt, now));
                    await outbox.SaveChangesAndFlushMessagesAsync(ct);
                }

                return;
            }

            var requested = items.GroupBy(i => i.ProductId).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
            var ids = requested.Keys.ToList();
            var stock = await db.StockItems.Where(s => ids.Contains(s.ProductId)).ToDictionaryAsync(s => s.ProductId, ct);

            var shortages = requested
                .Where(r => !stock.TryGetValue(r.Key, out var item) || item.Available < r.Value)
                .Select(r => r.Key)
                .ToList();

            if (shortages.Count > 0)
            {
                await outbox.PublishAsync(new StockReservationFailed(orderId, $"Insufficient stock for {string.Join(", ", shortages)}.", now));
                await outbox.SaveChangesAndFlushMessagesAsync(ct);
                return;
            }

            foreach (var (productId, quantity) in requested)
            {
                stock[productId].Reserve(quantity);
            }

            var reservation = Reservation.Create(
                orderId,
                requested.Select(r => new ReservationLine { ProductId = r.Key, Quantity = r.Value }),
                now,
                settings.Value.ReservationTtl);
            db.Reservations.Add(reservation);

            await outbox.PublishAsync(new StockReserved(orderId, reservation.ExpiresAt, now));
            await outbox.SaveChangesAndFlushMessagesAsync(ct);
        }, cancellationToken);

    public Task ConfirmAsync(Guid orderId, CancellationToken cancellationToken) =>
        ExecuteAsync(async (outbox, ct) =>
        {
            var db = outbox.DbContext;
            var reservation = await db.Reservations.SingleOrDefaultAsync(r => r.OrderId == orderId, ct);
            if (reservation is null || reservation.Status == ReservationStatus.Confirmed)
            {
                return;
            }

            var stock = await LoadStockAsync(db, reservation, ct);
            foreach (var line in reservation.Lines)
            {
                if (reservation.Status == ReservationStatus.Active)
                {
                    stock[line.ProductId].WriteOffReserved(line.Quantity);
                }
                else
                {
                    // Payment beat the expiry sweep by a hair: the hold is gone, take from free stock.
                    var shortfall = stock[line.ProductId].TakeFromAvailable(line.Quantity);
                    LogLatePayment(logger, orderId, line.ProductId, shortfall);
                }
            }

            reservation.MarkAs(ReservationStatus.Confirmed, clock.GetUtcNow());
            await outbox.SaveChangesAndFlushMessagesAsync(ct);
        }, cancellationToken);

    /// <summary>Compensation for a cancelled order: release a hold, or put sold items back on the shelf.</summary>
    public Task ReleaseAsync(Guid orderId, CancellationToken cancellationToken) =>
        ExecuteAsync(async (outbox, ct) =>
        {
            var db = outbox.DbContext;
            var reservation = await db.Reservations.SingleOrDefaultAsync(r => r.OrderId == orderId, ct);
            if (reservation is null || reservation.Status is ReservationStatus.Released or ReservationStatus.Expired)
            {
                return;
            }

            var stock = await LoadStockAsync(db, reservation, ct);
            foreach (var line in reservation.Lines)
            {
                if (reservation.Status == ReservationStatus.Active)
                {
                    stock[line.ProductId].Release(line.Quantity);
                }
                else
                {
                    stock[line.ProductId].Restock(line.Quantity);
                }
            }

            reservation.MarkAs(ReservationStatus.Released, clock.GetUtcNow());
            await outbox.SaveChangesAndFlushMessagesAsync(ct);
        }, cancellationToken);

    /// <summary>Releases one batch of overdue reservations. Returns how many were expired.</summary>
    public async Task<int> ExpireDueAsync(int batchSize, CancellationToken cancellationToken)
    {
        List<Guid> due;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var now = clock.GetUtcNow();
            due = await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().Reservations
                .Where(r => r.Status == ReservationStatus.Active && r.ExpiresAt <= now)
                .OrderBy(r => r.ExpiresAt)
                .Select(r => r.OrderId)
                .Take(batchSize)
                .ToListAsync(cancellationToken);
        }

        var expired = 0;
        foreach (var orderId in due)
        {
            var done = false;
            await ExecuteAsync(async (outbox, ct) =>
            {
                var db = outbox.DbContext;
                var now = clock.GetUtcNow();
                var reservation = await db.Reservations.SingleAsync(r => r.OrderId == orderId, ct);

                // Re-checked inside the unit of work: another instance or a payment may have got here first.
                if (reservation.Status != ReservationStatus.Active || reservation.ExpiresAt > now)
                {
                    return;
                }

                var stock = await LoadStockAsync(db, reservation, ct);
                foreach (var line in reservation.Lines)
                {
                    stock[line.ProductId].Release(line.Quantity);
                }

                reservation.MarkAs(ReservationStatus.Expired, now);
                await outbox.PublishAsync(new StockReservationExpired(orderId, now));
                await outbox.SaveChangesAndFlushMessagesAsync(ct);
                done = true;
            }, cancellationToken);

            expired += done ? 1 : 0;
        }

        return expired;
    }

    private static Task<Dictionary<Guid, StockItem>> LoadStockAsync(InventoryDbContext db, Reservation reservation, CancellationToken ct)
    {
        var ids = reservation.Lines.Select(l => l.ProductId).ToList();
        return db.StockItems.Where(s => ids.Contains(s.ProductId)).ToDictionaryAsync(s => s.ProductId, ct);
    }

    private async Task ExecuteAsync(Func<IDbContextOutbox<InventoryDbContext>, CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var outbox = scope.ServiceProvider.GetRequiredService<IDbContextOutbox<InventoryDbContext>>();
            try
            {
                await work(outbox, cancellationToken);
                return;
            }
            catch (DbUpdateException ex) when (attempt < MaxAttempts && IsConflict(ex))
            {
                LogConflict(logger, attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt * attempt), cancellationToken);
            }
        }
    }

    // Optimistic concurrency (xmin) or a concurrent insert of the same key.
    private static bool IsConflict(DbUpdateException ex) =>
        ex is DbUpdateConcurrencyException
        || ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation };

    [LoggerMessage(Level = LogLevel.Debug, Message = "Concurrent stock update, retrying (attempt {Attempt})")]
    private static partial void LogConflict(ILogger logger, int attempt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderId} was paid after its reservation of {ProductId} had been released; {Shortfall} unit(s) oversold")]
    private static partial void LogLatePayment(ILogger logger, Guid orderId, Guid productId, int shortfall);
}
