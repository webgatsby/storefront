using Basket.Api.Domain;
using StackExchange.Redis;

namespace Basket.Api.Infrastructure;

internal sealed class RedisCheckoutIdempotencyStore(IConnectionMultiplexer redis) : ICheckoutIdempotencyStore
{
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    private readonly IDatabase _database = redis.GetDatabase();

    public async Task<Guid?> TryClaimAsync(Guid buyerId, string idempotencyKey, Guid candidateId, CancellationToken cancellationToken)
    {
        var key = Key(buyerId, idempotencyKey);

        // SET NX is atomic: of two concurrent requests with the same key exactly one wins.
        if (await _database.StringSetAsync(key, candidateId.ToString("N"), Retention, When.NotExists))
        {
            return null;
        }

        var existing = await _database.StringGetAsync(key);
        return Guid.TryParseExact((string?)existing, "N", out var id) ? id : null;
    }

    public Task ReleaseAsync(Guid buyerId, string idempotencyKey, CancellationToken cancellationToken) =>
        _database.KeyDeleteAsync(Key(buyerId, idempotencyKey));

    private static RedisKey Key(Guid buyerId, string idempotencyKey) => $"basket:checkout:{buyerId:N}:{idempotencyKey}";
}
