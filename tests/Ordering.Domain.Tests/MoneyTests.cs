using Ordering.Domain.Orders;

namespace Ordering.Domain.Tests;

public sealed class MoneyTests
{
    [Theory]
    [InlineData("usd")]
    [InlineData("US")]
    [InlineData("USDT")]
    [InlineData("")]
    public void Rejects_invalid_currency_codes(string currency) =>
        Money.Create(1m, currency).IsFailure.ShouldBeTrue();

    [Fact]
    public void Rounds_to_cents_with_bankers_rounding() =>
        Money.Create(10.125m, "USD").Value.Amount.ShouldBe(10.12m);

    [Fact]
    public void Adding_different_currencies_is_a_bug() =>
        Should.Throw<InvalidOperationException>(() => Money.Zero("USD").Add(Money.Zero("EUR")));
}
