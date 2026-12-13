using Microsoft.EntityFrameworkCore;
using Ordering.Application.Abstractions;
using Wolverine.EntityFrameworkCore;

namespace Ordering.Infrastructure.Data;

internal sealed class OutboxUnitOfWork(IDbContextOutbox<OrderingDbContext> outbox) : IUnitOfWork
{
    public async Task CommitAsync(IReadOnlyCollection<object> integrationEvents, CancellationToken cancellationToken)
    {
        foreach (var integrationEvent in integrationEvents)
        {
            await outbox.PublishAsync(integrationEvent);
        }

        try
        {
            await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException("The order was changed concurrently.", ex);
        }
    }
}
