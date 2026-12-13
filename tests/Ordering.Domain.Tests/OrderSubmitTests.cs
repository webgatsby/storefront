using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using static Ordering.Domain.Tests.OrderBuilder;

namespace Ordering.Domain.Tests;

public sealed class OrderSubmitTests
{
    [Fact]
    public void Submit_computes_total_from_lines_and_raises_submitted()
    {
        var result = Order.Submit(Guid.NewGuid(), Guid.NewGuid(), "a@b.c", ShipTo, [Line(10.50m, 2), Line(3.25m, 4)], Now);

        result.IsSuccess.ShouldBeTrue();
        var order = result.Value;
        order.Status.ShouldBe(OrderStatus.Submitted);
        order.Total.Amount.ShouldBe(34.00m);
        order.Total.Currency.ShouldBe("USD");
        order.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<OrderSubmittedDomainEvent>();
    }

    [Fact]
    public void Submit_without_lines_fails() =>
        Order.Submit(Guid.NewGuid(), Guid.NewGuid(), "a@b.c", ShipTo, [], Now).Error.ShouldBe(OrderErrors.NoLines);

    [Fact]
    public void Submit_with_mixed_currencies_fails() =>
        Order.Submit(Guid.NewGuid(), Guid.NewGuid(), "a@b.c", ShipTo, [Line(currency: "USD"), Line(currency: "EUR")], Now)
            .Error.ShouldBe(OrderErrors.MixedCurrencies);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Submit_with_non_positive_quantity_fails(int quantity) =>
        Order.Submit(Guid.NewGuid(), Guid.NewGuid(), "a@b.c", ShipTo, [Line(quantity: quantity)], Now)
            .Error.ShouldBe(OrderErrors.NonPositiveQuantity);

    [Fact]
    public void Submit_with_the_same_product_twice_fails()
    {
        var productId = Guid.NewGuid();
        Order.Submit(Guid.NewGuid(), Guid.NewGuid(), "a@b.c", ShipTo, [Line(productId: productId), Line(productId: productId)], Now)
            .Error.ShouldBe(OrderErrors.DuplicateProduct);
    }

    [Fact]
    public void Submit_with_negative_price_fails() =>
        Order.Submit(Guid.NewGuid(), Guid.NewGuid(), "a@b.c", ShipTo, [Line(price: -1m)], Now)
            .Error.ShouldBe(OrderErrors.NegativeAmount);

    [Fact]
    public void Submit_with_too_many_lines_fails() =>
        Order.Submit(Guid.NewGuid(), Guid.NewGuid(), "a@b.c", ShipTo, [.. Enumerable.Range(0, OrderErrors.MaxLines + 1).Select(_ => Line())], Now)
            .Error.ShouldBe(OrderErrors.TooManyLines);
}
