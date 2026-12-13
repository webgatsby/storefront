using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Payment.Api.Domain;

public sealed class PaymentGatewaySettings
{
    public const string SectionName = "PaymentGateway";

    /// <summary>Charges above this amount are declined, which makes the failure path easy to trigger.</summary>
    [Range(0, double.MaxValue)]
    public decimal DeclineAmountsAbove { get; set; } = 1_000m;

    /// <summary>Share of calls that fail transiently, to exercise retries. 0 disables it.</summary>
    [Range(0.0, 1.0)]
    public double TransientFailureRate { get; set; }

    [Range(typeof(TimeSpan), "00:00:00", "00:00:10")]
    public TimeSpan Latency { get; set; } = TimeSpan.FromMilliseconds(150);
}

/// <summary>Stand-in for a real provider with the same contract: idempotent charges, declines, outages.</summary>
internal sealed class SimulatedPaymentGateway(IOptionsMonitor<PaymentGatewaySettings> settings, TimeProvider clock) : IPaymentGateway
{
    private readonly ConcurrentDictionary<Guid, ChargeResult> _charges = new();

    public async Task<ChargeResult> ChargeAsync(Guid idempotencyKey, Guid buyerId, decimal amount, string currency, CancellationToken cancellationToken)
    {
        await SimulateNetworkAsync(cancellationToken);

        return _charges.GetOrAdd(idempotencyKey, _ => amount > settings.CurrentValue.DeclineAmountsAbove
            ? new ChargeResult.Declined($"Amount exceeds the card limit of {settings.CurrentValue.DeclineAmountsAbove} {currency}.")
            : new ChargeResult.Approved($"sim_{idempotencyKey:N}"));
    }

    public Task RefundAsync(string providerReference, CancellationToken cancellationToken) =>
        SimulateNetworkAsync(cancellationToken);

    private async Task SimulateNetworkAsync(CancellationToken cancellationToken)
    {
        var current = settings.CurrentValue;
        if (current.Latency > TimeSpan.Zero)
        {
            await Task.Delay(current.Latency, clock, cancellationToken);
        }

#pragma warning disable CA5394 // Not security-relevant: random fault injection.
        if (current.TransientFailureRate > 0 && Random.Shared.NextDouble() < current.TransientFailureRate)
#pragma warning restore CA5394
        {
            throw new PaymentProviderUnavailableException("Simulated provider outage.");
        }
    }
}
