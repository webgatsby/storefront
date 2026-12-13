using FluentValidation;
using Inventory.Api.Data;
using Inventory.Api.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Storefront.Common;
using Storefront.ServiceDefaults.Http;
using Storefront.ServiceDefaults.Security;

namespace Inventory.Api.Endpoints;

public static class StockEndpoints
{
    public sealed record StockResponse(Guid ProductId, string ProductName, int OnHand, int Reserved, int Available);

    public sealed record SetOnHandRequest(int OnHand);

    internal sealed class SetOnHandValidator : AbstractValidator<SetOnHandRequest>
    {
        public SetOnHandValidator() => RuleFor(r => r.OnHand).InclusiveBetween(0, 1_000_000);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var inventory = app.MapGroup("/api/inventory")
            .WithTags("Inventory")
            .RequireAuthorization(Policies.Admin);

        inventory.MapGet("/{productId:guid}", GetAsync).WithName("GetStock");
        inventory.MapPut("/{productId:guid}", SetOnHandAsync).WithName("SetStockOnHand").WithValidation<SetOnHandRequest>();
    }

    internal static async Task<Results<Ok<StockResponse>, NotFound>> GetAsync(Guid productId, InventoryDbContext db, CancellationToken cancellationToken)
    {
        var stock = await db.StockItems.AsNoTracking().SingleOrDefaultAsync(s => s.ProductId == productId, cancellationToken);
        return stock is null ? TypedResults.NotFound() : TypedResults.Ok(ToResponse(stock));
    }

    /// <summary>Stock count after a delivery or an audit. Cannot drop below what is already reserved.</summary>
    internal static async Task<Results<Ok<StockResponse>, ProblemHttpResult>> SetOnHandAsync(
        Guid productId,
        SetOnHandRequest request,
        InventoryDbContext db,
        CancellationToken cancellationToken)
    {
        var stock = await db.StockItems.SingleOrDefaultAsync(s => s.ProductId == productId, cancellationToken);
        if (stock is null)
        {
            return Error.NotFound("inventory.unknown_product", $"Product '{productId}' is not stocked.").ToProblem();
        }

        if (!stock.TrySetOnHand(request.OnHand))
        {
            return Error.Conflict("inventory.below_reserved", $"{stock.Reserved} unit(s) are reserved; on-hand cannot be lower.").ToProblem();
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict("inventory.concurrent_update", "Stock changed while saving. Retry.").ToProblem();
        }

        return TypedResults.Ok(ToResponse(stock));
    }

    private static StockResponse ToResponse(StockItem s) => new(s.ProductId, s.ProductName, s.OnHand, s.Reserved, s.Available);
}
