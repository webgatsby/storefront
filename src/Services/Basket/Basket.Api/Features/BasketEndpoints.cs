using System.Security.Claims;
using Basket.Api.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Storefront.ServiceDefaults.Http;
using Storefront.ServiceDefaults.Security;

namespace Basket.Api.Features;

public static class BasketEndpoints
{
    public sealed record BasketResponse(IReadOnlyList<BasketLineResponse> Lines, decimal Total, string? Currency);

    public sealed record BasketLineResponse(Guid ProductId, string Name, decimal UnitPrice, int Quantity, decimal LineTotal, bool IsAvailable);

    public sealed record SetQuantityRequest(int Quantity);

    internal sealed class SetQuantityValidator : AbstractValidator<SetQuantityRequest>
    {
        public SetQuantityValidator() =>
            RuleFor(r => r.Quantity).InclusiveBetween(0, CustomerBasket.MaxQuantityPerLine);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var basket = app.MapGroup("/api/basket")
            .WithTags("Basket")
            .RequireAuthorization(Policies.Customer);

        basket.MapGet("/", GetAsync).WithName("GetBasket");
        basket.MapPut("/items/{productId:guid}", SetQuantityAsync)
            .WithName("SetBasketItemQuantity")
            .WithValidation<SetQuantityRequest>();
        basket.MapDelete("/", ClearAsync).WithName("ClearBasket");
        Checkout.Map(basket);
    }

    /// <summary>Returns the basket priced with current catalog prices; stale lines are flagged, not silently dropped.</summary>
    internal static async Task<Results<Ok<BasketResponse>, ProblemHttpResult>> GetAsync(
        ClaimsPrincipal user,
        IBasketRepository baskets,
        ICatalogPricing pricing,
        CancellationToken cancellationToken)
    {
        var basket = await baskets.GetAsync(user.GetUserId(), cancellationToken);
        var priced = await pricing.GetProductsAsync([.. basket.Lines.Select(l => l.ProductId)], cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error.ToProblem();
        }

        var lines = basket.Lines
            .Select(line => priced.Value.TryGetValue(line.ProductId, out var product)
                ? new BasketLineResponse(line.ProductId, product.Name, product.Price, line.Quantity, product.Price * line.Quantity, product.IsAvailable)
                : new BasketLineResponse(line.ProductId, string.Empty, 0m, line.Quantity, 0m, IsAvailable: false))
            .ToList();

        var total = lines.Where(l => l.IsAvailable).Sum(l => l.LineTotal);
        var currency = priced.Value.Values.Select(p => p.Currency).FirstOrDefault();
        return TypedResults.Ok(new BasketResponse(lines, total, currency));
    }

    internal static async Task<Results<NoContent, ProblemHttpResult>> SetQuantityAsync(
        Guid productId,
        SetQuantityRequest request,
        ClaimsPrincipal user,
        IBasketRepository baskets,
        ICatalogPricing pricing,
        CancellationToken cancellationToken)
    {
        if (request.Quantity > 0)
        {
            var priced = await pricing.GetProductsAsync([productId], cancellationToken);
            if (priced.IsFailure)
            {
                return priced.Error.ToProblem();
            }

            if (!priced.Value.TryGetValue(productId, out var product) || !product.IsAvailable)
            {
                return BasketErrors.ProductUnavailable([productId]).ToProblem();
            }
        }

        var basket = await baskets.GetAsync(user.GetUserId(), cancellationToken);
        var result = basket.SetQuantity(productId, request.Quantity);
        if (result.IsFailure)
        {
            return result.Error.ToProblem();
        }

        await baskets.SaveAsync(basket, cancellationToken);
        return TypedResults.NoContent();
    }

    internal static async Task<NoContent> ClearAsync(ClaimsPrincipal user, IBasketRepository baskets, CancellationToken cancellationToken)
    {
        await baskets.DeleteAsync(user.GetUserId(), cancellationToken);
        return TypedResults.NoContent();
    }
}
