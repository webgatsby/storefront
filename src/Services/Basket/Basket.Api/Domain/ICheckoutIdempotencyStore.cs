namespace Basket.Api.Domain;

public interface ICheckoutIdempotencyStore
{
    /// <summary>
    /// Atomically claims <paramref name="idempotencyKey"/> for <paramref name="candidateId"/>.
    /// Returns the id already bound to the key when it was claimed before.
    /// </summary>
    Task<Guid?> TryClaimAsync(Guid buyerId, string idempotencyKey, Guid candidateId, CancellationToken cancellationToken);

    Task ReleaseAsync(Guid buyerId, string idempotencyKey, CancellationToken cancellationToken);
}
