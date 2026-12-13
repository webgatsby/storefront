using Microsoft.Extensions.Options;

namespace Inventory.Api.Domain;

/// <summary>
/// Periodically releases holds for orders that were not paid in time. Safe to run on several
/// instances: each expiry re-checks the reservation under optimistic concurrency.
/// </summary>
internal sealed partial class ReservationExpiryWorker(
    StockLedger ledger,
    IOptions<InventorySettings> settings,
    TimeProvider clock,
    ILogger<ReservationExpiryWorker> logger) : BackgroundService
{
    private const int BatchSize = 100;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(settings.Value.ExpirationScanInterval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                int expired;
                do
                {
                    expired = await ledger.ExpireDueAsync(BatchSize, stoppingToken);
                    if (expired > 0)
                    {
                        LogExpired(logger, expired);
                    }
                }
                while (expired == BatchSize);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A failed sweep is retried on the next tick; the worker itself must keep running.
                LogSweepFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Released {Count} expired reservation(s)")]
    private static partial void LogExpired(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Reservation expiry sweep failed")]
    private static partial void LogSweepFailed(ILogger logger, Exception exception);
}
