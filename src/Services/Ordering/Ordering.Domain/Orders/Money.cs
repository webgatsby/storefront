using Storefront.Common;

namespace Ordering.Domain.Orders;

public readonly record struct Money
{
    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public string Currency { get; }

    public static Result<Money> Create(decimal amount, string currency)
    {
        if (amount < 0)
        {
            return OrderErrors.NegativeAmount;
        }

        if (currency is not { Length: 3 } || !currency.All(char.IsAsciiLetterUpper))
        {
            return OrderErrors.InvalidCurrency(currency);
        }

        return new Money(decimal.Round(amount, 2, MidpointRounding.ToEven), currency);
    }

    public static Money Zero(string currency) => new(0m, currency);

    public Money Multiply(int factor) => new(Amount * factor, Currency);

    public Money Add(Money other) =>
        other.Currency == Currency
            ? new Money(Amount + other.Amount, Currency)
            : throw new InvalidOperationException($"Cannot add {other.Currency} to {Currency}.");

    public override string ToString() => $"{Amount:0.00} {Currency}";
}
