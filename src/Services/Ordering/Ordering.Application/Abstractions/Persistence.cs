using Ordering.Domain.Orders;

namespace Ordering.Application.Abstractions;

public interface IOrderRepository
{
    Task<Order?> GetAsync(Guid orderId, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid orderId, CancellationToken cancellationToken);

    void Add(Order order);
}

/// <summary>
/// Commits tracked changes together with the integration events in one database transaction
/// (transactional outbox). Events are relayed to the broker after the commit.
/// </summary>
public interface IUnitOfWork
{
    Task CommitAsync(IReadOnlyCollection<object> integrationEvents, CancellationToken cancellationToken);
}

/// <summary>Raised when another writer changed the order between our read and write.</summary>
public sealed class ConcurrencyConflictException(string message, Exception innerException)
    : Exception(message, innerException);
