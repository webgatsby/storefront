using Basket.Api.Domain;
using Basket.Api.Infrastructure;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Basket.Api.Tests;

public sealed class RedisStoresTests : IAsyncLifetime
{
    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();
    private ConnectionMultiplexer _connection = null!;

    public async ValueTask InitializeAsync()
    {
        await _redis.StartAsync();
        _connection = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString());
    }

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
        await _redis.DisposeAsync();
    }

    [Fact]
    public async Task Exactly_one_of_many_concurrent_checkouts_claims_the_key()
    {
        var store = new RedisCheckoutIdempotencyStore(_connection);
        var buyerId = Guid.NewGuid();
        var candidates = Enumerable.Range(0, 16).Select(_ => Guid.NewGuid()).ToList();

        var results = await Task.WhenAll(candidates.Select(id => store.TryClaimAsync(buyerId, "same-key", id, TestContext.Current.CancellationToken)));

        results.Count(r => r is null).ShouldBe(1);
        var winner = candidates[Array.IndexOf(results, null)];
        results.Where(r => r is not null).ShouldAllBe(r => r == winner);
    }

    [Fact]
    public async Task Basket_round_trips_and_empty_basket_is_removed()
    {
        var repository = new RedisBasketRepository(_connection);
        var basket = new CustomerBasket(Guid.NewGuid());
        basket.SetQuantity(Guid.NewGuid(), 2);

        await repository.SaveAsync(basket, TestContext.Current.CancellationToken);
        var loaded = await repository.GetAsync(basket.BuyerId, TestContext.Current.CancellationToken);
        loaded.Lines.ShouldBe(basket.Lines);

        loaded.SetQuantity(loaded.Lines[0].ProductId, 0);
        await repository.SaveAsync(loaded, TestContext.Current.CancellationToken);
        (await _connection.GetDatabase().KeyExistsAsync($"basket:{basket.BuyerId:N}")).ShouldBeFalse();
    }
}
