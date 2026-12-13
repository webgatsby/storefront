using Storefront.Common;

namespace Basket.Api.Domain;

public sealed class CustomerBasket
{
    public const int MaxLines = 50;
    public const int MaxQuantityPerLine = 99;

    public CustomerBasket(Guid buyerId, IEnumerable<BasketLine>? lines = null)
    {
        BuyerId = buyerId;
        Lines = lines?.ToList() ?? [];
    }

    public Guid BuyerId { get; }

    public List<BasketLine> Lines { get; }

    public bool IsEmpty => Lines.Count == 0;

    /// <summary>Sets the quantity of a product; zero removes the line.</summary>
    public Result SetQuantity(Guid productId, int quantity)
    {
        if (quantity is < 0 or > MaxQuantityPerLine)
        {
            return BasketErrors.QuantityOutOfRange;
        }

        var index = Lines.FindIndex(l => l.ProductId == productId);
        if (quantity == 0)
        {
            if (index >= 0)
            {
                Lines.RemoveAt(index);
            }

            return Result.Success();
        }

        if (index >= 0)
        {
            Lines[index] = Lines[index] with { Quantity = quantity };
            return Result.Success();
        }

        if (Lines.Count >= MaxLines)
        {
            return BasketErrors.TooManyLines;
        }

        Lines.Add(new BasketLine(productId, quantity));
        return Result.Success();
    }
}

public sealed record BasketLine(Guid ProductId, int Quantity);

public static class BasketErrors
{
    public static readonly Error QuantityOutOfRange = Error.Validation(
        "basket.quantity_out_of_range", $"Quantity must be between 0 and {CustomerBasket.MaxQuantityPerLine}.");

    public static readonly Error TooManyLines = Error.Validation(
        "basket.too_many_lines", $"A basket holds at most {CustomerBasket.MaxLines} different products.");

    public static readonly Error Empty = Error.Validation("basket.empty", "The basket is empty.");

    public static Error ProductUnavailable(IEnumerable<Guid> ids) => Error.Conflict(
        "basket.product_unavailable", $"Products are no longer available: {string.Join(", ", ids)}.");

    public static readonly Error CatalogUnavailable = Error.Unavailable(
        "basket.catalog_unavailable", "Prices cannot be confirmed right now. Try again shortly.");
}
