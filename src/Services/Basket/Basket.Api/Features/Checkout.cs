using System.Security.Claims;
using Basket.Api.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Storefront.Common;
using Storefront.Contracts.Events;
using Storefront.ServiceDefaults.Http;
using Storefront.ServiceDefaults.Security;
using Wolverine;

namespace Basket.Api.Features;

public static class Checkout
{
    public const string IdempotencyHeader = "Idempotency-Key";
    private const int MaxIdempotencyKeyLength = 64;

    public sealed record Request(string Recipient, string Street, string City, string PostalCode, string Country);

    public sealed record Response(Guid OrderId);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(r => r.Recipient).NotEmpty().MaximumLength(200);
            RuleFor(r => r.Street).NotEmpty().MaximumLength(200);
            RuleFor(r => r.City).NotEmpty().MaximumLength(100);
            RuleFor(r => r.PostalCode).NotEmpty().MaximumLength(20);
            RuleFor(r => r.Country).NotEmpty().Length(2).WithMessage("Country must be an ISO 3166-1 alpha-2 code.");
        }
    }

    public static void Map(RouteGroupBuilder basket) =>
        basket.MapPost("/checkout", HandleAsync)
            .WithName("CheckoutBasket")
            .WithSummary("Submits the basket as an order. Requires an Idempotency-Key header; repeating the call with the same key returns the same order id.")
            .WithValidation<Request>();

    internal static async Task<Results<Accepted<Response>, ProblemHttpResult>> HandleAsync(
        Request request,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
        ClaimsPrincipal user,
        CheckoutService checkout,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > MaxIdempotencyKeyLength)
        {
            return Error.Validation("basket.idempotency_key_required", $"Header '{IdempotencyHeader}' (1-{MaxIdempotencyKeyLength} characters) is required.").ToProblem();
        }

        var address = new ShippingAddress(request.Recipient, request.Street, request.City, request.PostalCode, request.Country.ToUpperInvariant());
        var result = await checkout.CheckoutAsync(user.GetUserId(), user.GetEmail(), address, idempotencyKey, cancellationToken);

        // The order is created asynchronously by Ordering, hence 202 and a link to poll.
        return result.IsSuccess
            ? TypedResults.Accepted($"/api/orders/{result.Value}", new Response(result.Value))
            : result.Error.ToProblem();
    }
}

public sealed class CheckoutService(
    IBasketRepository baskets,
    ICatalogPricing pricing,
    ICheckoutIdempotencyStore idempotency,
    IMessageBus bus,
    TimeProvider clock)
{
    /// <summary>
    /// Basket has no database, so there is no outbox here. Instead: claim the idempotency key,
    /// publish with broker confirmation, and only then delete the basket. If publishing fails the key is
    /// released and the basket kept, so the client can simply retry. A duplicate publish is harmless:
    /// Ordering uses the checkout id as the order id (see ADR 0004).
    /// </summary>
    public async Task<Result<Guid>> CheckoutAsync(
        Guid buyerId,
        string buyerEmail,
        ShippingAddress address,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var checkoutId = Guid.CreateVersion7(now);

        if (await idempotency.TryClaimAsync(buyerId, idempotencyKey, checkoutId, cancellationToken) is { } existing)
        {
            return existing;
        }

        try
        {
            var result = await PublishCheckoutAsync(buyerId, buyerEmail, address, checkoutId, now, cancellationToken);
            if (result.IsFailure)
            {
                await idempotency.ReleaseAsync(buyerId, idempotencyKey, CancellationToken.None);
            }

            return result;
        }
        catch
        {
            await idempotency.ReleaseAsync(buyerId, idempotencyKey, CancellationToken.None);
            throw;
        }
    }

    private async Task<Result<Guid>> PublishCheckoutAsync(
        Guid buyerId,
        string buyerEmail,
        ShippingAddress address,
        Guid checkoutId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var basket = await baskets.GetAsync(buyerId, cancellationToken);
        if (basket.IsEmpty)
        {
            return BasketErrors.Empty;
        }

        var priced = await pricing.GetProductsAsync([.. basket.Lines.Select(l => l.ProductId)], cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        var unavailable = basket.Lines
            .Where(l => !priced.Value.TryGetValue(l.ProductId, out var p) || !p.IsAvailable)
            .Select(l => l.ProductId)
            .ToList();
        if (unavailable.Count > 0)
        {
            return BasketErrors.ProductUnavailable(unavailable);
        }

        var lines = basket.Lines
            .Select(l =>
            {
                var product = priced.Value[l.ProductId];
                return new CheckoutLine(l.ProductId, product.Name, product.Price, product.Currency, l.Quantity);
            })
            .ToList();

        await bus.PublishAsync(new BasketCheckedOut(checkoutId, buyerId, buyerEmail, address, lines, now));
        await baskets.DeleteAsync(buyerId, cancellationToken);

        return checkoutId;
    }
}
