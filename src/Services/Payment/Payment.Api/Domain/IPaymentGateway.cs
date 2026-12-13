namespace Payment.Api.Domain;

public abstract record ChargeResult
{
    public sealed record Approved(string ProviderReference) : ChargeResult;

    public sealed record Declined(string Reason) : ChargeResult;
}

/// <summary>The provider could not be reached or answered with a transient error; safe to retry.</summary>
public sealed class PaymentProviderUnavailableException(string message) : Exception(message);

/// <summary>
/// Port to an external payment provider. The order id is passed as the provider-side idempotency key,
/// so a retried charge never captures money twice.
/// </summary>
public interface IPaymentGateway
{
    Task<ChargeResult> ChargeAsync(Guid idempotencyKey, Guid buyerId, decimal amount, string currency, CancellationToken cancellationToken);

    Task RefundAsync(string providerReference, CancellationToken cancellationToken);
}
