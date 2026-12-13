using System.Text.Json;
using Basket.Api.Domain;
using StackExchange.Redis;

namespace Basket.Api.Infrastructure;

internal sealed class RedisBasketRepository(IConnectionMultiplexer redis) : IBasketRepository
{
    /// <summary>Abandoned baskets expire on their own; every write extends the lifetime.</summary>
    private static readonly TimeSpan TimeToLive = TimeSpan.FromDays(30);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IDatabase _database = redis.GetDatabase();

    public async Task<CustomerBasket> GetAsync(Guid buyerId, CancellationToken cancellationToken)
    {
        var value = await _database.StringGetAsync(Key(buyerId));
        if (value.IsNullOrEmpty)
        {
            return new CustomerBasket(buyerId);
        }

        var lines = JsonSerializer.Deserialize<List<BasketLine>>((string)value!, JsonOptions) ?? [];
        return new CustomerBasket(buyerId, lines);
    }

    public Task SaveAsync(CustomerBasket basket, CancellationToken cancellationToken) =>
        basket.IsEmpty
            ? DeleteAsync(basket.BuyerId, cancellationToken)
            : _database.StringSetAsync(Key(basket.BuyerId), JsonSerializer.Serialize(basket.Lines, JsonOptions), TimeToLive);

    public Task DeleteAsync(Guid buyerId, CancellationToken cancellationToken) =>
        _database.KeyDeleteAsync(Key(buyerId));

    private static RedisKey Key(Guid buyerId) => $"basket:{buyerId:N}";
}
