using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Ordering.Application.Abstractions;
using Ordering.Application.Orders;
using Ordering.Application.Orders.Queries;
using Storefront.ServiceDefaults.Http;
using Storefront.ServiceDefaults.Security;

namespace Ordering.Api.Endpoints;

public static class OrderEndpoints
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public sealed record CancelRequest(string? Reason);

    internal sealed class CancelRequestValidator : AbstractValidator<CancelRequest>
    {
        public CancelRequestValidator() => RuleFor(r => r.Reason).MaximumLength(500);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var orders = app.MapGroup("/api/orders")
            .WithTags("Orders")
            .RequireAuthorization(Policies.Customer);

        orders.MapGet("/", ListMineAsync).WithName("ListMyOrders");
        orders.MapGet("/{id:guid}", GetAsync).WithName("GetOrder");
        orders.MapPost("/{id:guid}/cancel", CancelAsync).WithName("CancelOrder").WithValidation<CancelRequest>();
        orders.MapPost("/{id:guid}/ship", ShipAsync).WithName("ShipOrder").RequireAuthorization(Policies.Admin);
        orders.MapPost("/{id:guid}/complete", CompleteAsync).WithName("CompleteOrder").RequireAuthorization(Policies.Admin);
    }

    internal static async Task<Results<Ok<OrderPage>, ProblemHttpResult>> ListMineAsync(
        ClaimsPrincipal user,
        IOrderQueries queries,
        string? cursor,
        int? limit,
        CancellationToken cancellationToken)
    {
        var take = limit ?? DefaultPageSize;
        if (take is < 1 or > MaxPageSize)
        {
            return Storefront.Common.Error.Validation("ordering.invalid_limit", $"Limit must be between 1 and {MaxPageSize}.").ToProblem();
        }

        return TypedResults.Ok(await queries.ListForBuyerAsync(user.GetUserId(), cursor, take, cancellationToken));
    }

    internal static async Task<Results<Ok<OrderDetails>, NotFound>> GetAsync(
        Guid id,
        ClaimsPrincipal user,
        IOrderQueries queries,
        CancellationToken cancellationToken)
    {
        var order = await queries.GetAsync(id, cancellationToken);

        // The order may not exist yet right after checkout (it is created asynchronously): clients poll.
        return order is not null && ToRequester(user).CanAccess(order.BuyerId)
            ? TypedResults.Ok(order)
            : TypedResults.NotFound();
    }

    internal static async Task<Results<NoContent, ProblemHttpResult>> CancelAsync(
        Guid id,
        CancelRequest request,
        ClaimsPrincipal user,
        OrderCommandHandler orders,
        CancellationToken cancellationToken)
    {
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? "Cancelled by request." : request.Reason.Trim();
        return ToResponse(await ExecuteAsync(() => orders.CancelAsync(id, ToRequester(user), reason, cancellationToken)));
    }

    internal static async Task<Results<NoContent, ProblemHttpResult>> ShipAsync(Guid id, OrderCommandHandler orders, CancellationToken cancellationToken) =>
        ToResponse(await ExecuteAsync(() => orders.ShipAsync(id, cancellationToken)));

    internal static async Task<Results<NoContent, ProblemHttpResult>> CompleteAsync(Guid id, OrderCommandHandler orders, CancellationToken cancellationToken) =>
        ToResponse(await ExecuteAsync(() => orders.CompleteAsync(id, cancellationToken)));

    private static Requester ToRequester(ClaimsPrincipal user) => new(user.GetUserId(), user.IsInRole(Roles.Admin));

    private static async Task<Storefront.Common.Result> ExecuteAsync(Func<Task<Storefront.Common.Result>> command)
    {
        try
        {
            return await command();
        }
        catch (ConcurrencyConflictException)
        {
            return Storefront.Common.Error.Conflict("ordering.concurrent_update", "The order changed while processing the request. Retry.");
        }
    }

    private static Results<NoContent, ProblemHttpResult> ToResponse(Storefront.Common.Result result) =>
        result.IsSuccess ? TypedResults.NoContent() : result.Error.ToProblem();
}
