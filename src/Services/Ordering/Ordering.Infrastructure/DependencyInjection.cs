using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Ordering.Application.Abstractions;
using Ordering.Application.Orders;
using Ordering.Application.Orders.Queries;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Queries;

namespace Ordering.Infrastructure;

public static class DependencyInjection
{
    public const string DatabaseResource = "ordering-db";

    public static IHostApplicationBuilder AddOrderingInfrastructure(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<OrderingDbContext>(DatabaseResource);
        builder.AddNpgsqlDataSource(DatabaseResource);

        builder.Services.AddScoped<IOrderRepository, OrderRepository>();
        builder.Services.AddScoped<IUnitOfWork, OutboxUnitOfWork>();
        builder.Services.AddScoped<IOrderQueries, DapperOrderQueries>();

        builder.Services.AddScoped<OrderCommandHandler>();
        builder.Services.AddSingleton<OrderingMetrics>();

        return builder;
    }
}
