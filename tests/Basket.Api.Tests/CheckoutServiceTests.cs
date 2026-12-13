using Basket.Api.Domain;
using Basket.Api.Features;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Storefront.Common;
using Storefront.Contracts.Events;
using Wolverine;

namespace Basket.Api.Tests;

public sealed class CheckoutServiceTests
{
    private static readonly ShippingAddress Address = new("Alice", "1 Main St", "Springfield", "12345", "US");

    private readonly Guid _buyerId = Guid.NewGuid();
    private readonly Guid _productId = Guid.NewGuid();
    private readonly IBasketRepository _baskets = Substitute.For<IBasketRepository>();
    private readonly ICatalogPricing _pricing = Substitute.For<ICatalogPricing>();
    private readonly ICheckoutIdempotencyStore _idempotency = Substitute.For<ICheckoutIdempotencyStore>();
    private readonly IMessageBus _bus = Substitute.For<IMessageBus>();
    private readonly CheckoutService _service;

    public CheckoutServiceTests()
    {
        _service = new CheckoutService(_baskets, _pricing, _idempotency, _bus, new FakeTimeProvider());
        _baskets.GetAsync(_buyerId, Arg.Any<CancellationToken>()).Returns(new CustomerBasket(_buyerId, [new BasketLine(_productId, 3)]));
        _idempotency.TryClaimAsync(_buyerId, Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Guid?)null);
        PriceProduct(isAvailable: true);
    }

    [Fact]
    public async Task Publishes_server_side_prices_and_empties_the_basket()
    {
        var result = await _service.CheckoutAsync(_buyerId, "a@b.c", Address, "key-1", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        await _bus.Received(1).PublishAsync(
            Arg.Is<BasketCheckedOut>(e => e.CheckoutId == result.Value && e.Lines.Single().UnitPrice == 12.50m && e.Lines.Single().Quantity == 3),
            Arg.Any<DeliveryOptions?>());
        await _baskets.Received(1).DeleteAsync(_buyerId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Repeating_the_idempotency_key_returns_the_first_order_without_publishing()
    {
        var firstOrderId = Guid.NewGuid();
        _idempotency.TryClaimAsync(_buyerId, "key-1", Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(firstOrderId);

        var result = await _service.CheckoutAsync(_buyerId, "a@b.c", Address, "key-1", TestContext.Current.CancellationToken);

        result.Value.ShouldBe(firstOrderId);
        await _bus.DidNotReceiveWithAnyArgs().PublishAsync(default(BasketCheckedOut)!, default);
    }

    [Fact]
    public async Task Unavailable_products_block_checkout_and_free_the_key()
    {
        PriceProduct(isAvailable: false);

        var result = await _service.CheckoutAsync(_buyerId, "a@b.c", Address, "key-1", TestContext.Current.CancellationToken);

        result.Error!.Code.ShouldBe("basket.product_unavailable");
        await _idempotency.Received(1).ReleaseAsync(_buyerId, "key-1", Arg.Any<CancellationToken>());
        await _baskets.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Broker_failure_keeps_the_basket_and_frees_the_key_for_a_retry()
    {
        _bus.PublishAsync(Arg.Any<BasketCheckedOut>(), Arg.Any<DeliveryOptions?>()).ThrowsAsync(new TimeoutException("broker down"));

        await Should.ThrowAsync<TimeoutException>(() => _service.CheckoutAsync(_buyerId, "a@b.c", Address, "key-1", TestContext.Current.CancellationToken));

        await _idempotency.Received(1).ReleaseAsync(_buyerId, "key-1", Arg.Any<CancellationToken>());
        await _baskets.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Empty_basket_cannot_be_checked_out()
    {
        _baskets.GetAsync(_buyerId, Arg.Any<CancellationToken>()).Returns(new CustomerBasket(_buyerId));

        var result = await _service.CheckoutAsync(_buyerId, "a@b.c", Address, "key-1", TestContext.Current.CancellationToken);

        result.Error.ShouldBe(BasketErrors.Empty);
    }

    private void PriceProduct(bool isAvailable) =>
        _pricing.GetProductsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyDictionary<Guid, PricedProduct>>(new Dictionary<Guid, PricedProduct>
            {
                [_productId] = new(_productId, "Keyboard", 12.50m, "USD", isAvailable),
            }));
}
