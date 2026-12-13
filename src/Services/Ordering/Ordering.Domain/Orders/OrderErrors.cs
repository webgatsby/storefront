using Storefront.Common;

namespace Ordering.Domain.Orders;

public static class OrderErrors
{
    public const int MaxLines = 50;

    public static readonly Error NoLines = Error.Validation("ordering.no_lines", "An order must contain at least one line.");

    public static readonly Error TooManyLines = Error.Validation("ordering.too_many_lines", $"An order holds at most {MaxLines} lines.");

    public static readonly Error MixedCurrencies = Error.Validation("ordering.mixed_currencies", "All lines must be priced in the same currency.");

    public static readonly Error NonPositiveQuantity = Error.Validation("ordering.non_positive_quantity", "Quantities must be positive.");

    public static readonly Error DuplicateProduct = Error.Validation("ordering.duplicate_product", "Each product may appear in one line only.");

    public static readonly Error NegativeAmount = Error.Validation("ordering.negative_amount", "Amounts cannot be negative.");

    public static Error InvalidCurrency(string? currency) =>
        Error.Validation("ordering.invalid_currency", $"'{currency}' is not an ISO 4217 currency code.");

    public static Error NotFound(Guid orderId) =>
        Error.NotFound("ordering.order_not_found", $"Order '{orderId}' does not exist.");

    public static Error InvalidTransition(OrderStatus from, string action) =>
        Error.Conflict("ordering.invalid_transition", $"Cannot {action} an order that is {from}.");
}
