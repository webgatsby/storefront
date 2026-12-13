using Basket.Api.Domain;

namespace Basket.Api.Tests;

public sealed class CustomerBasketTests
{
    private readonly CustomerBasket _basket = new(Guid.NewGuid());

    [Fact]
    public void Setting_a_quantity_adds_updates_and_removes_lines()
    {
        var productId = Guid.NewGuid();

        _basket.SetQuantity(productId, 2);
        _basket.Lines.ShouldHaveSingleItem().Quantity.ShouldBe(2);

        _basket.SetQuantity(productId, 5);
        _basket.Lines.ShouldHaveSingleItem().Quantity.ShouldBe(5);

        _basket.SetQuantity(productId, 0);
        _basket.IsEmpty.ShouldBeTrue();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(CustomerBasket.MaxQuantityPerLine + 1)]
    public void Quantity_outside_bounds_is_rejected(int quantity) =>
        _basket.SetQuantity(Guid.NewGuid(), quantity).Error.ShouldBe(BasketErrors.QuantityOutOfRange);

    [Fact]
    public void Basket_has_a_line_limit()
    {
        for (var i = 0; i < CustomerBasket.MaxLines; i++)
        {
            _basket.SetQuantity(Guid.NewGuid(), 1).IsSuccess.ShouldBeTrue();
        }

        _basket.SetQuantity(Guid.NewGuid(), 1).Error.ShouldBe(BasketErrors.TooManyLines);
    }
}
