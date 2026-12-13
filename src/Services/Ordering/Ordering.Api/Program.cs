using FluentValidation;
using Ordering.Api.Endpoints;
using Ordering.Infrastructure;
using Ordering.Infrastructure.Data;
using Storefront.Contracts.Events;
using Storefront.Messaging;
using Storefront.ServiceDefaults;
using Storefront.ServiceDefaults.Data;
using Storefront.ServiceDefaults.Security;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddStorefrontAuthentication();
builder.AddOrderingInfrastructure();

builder.AddStorefrontMessaging(messaging =>
{
    messaging.DurableStorageConnectionName = DependencyInjection.DatabaseResource;
    messaging.UseEntityFrameworkCore = true;
    messaging.Configure = wolverine =>
    {
        wolverine.ListenToIntegrationEvents(
            "ordering",
            typeof(BasketCheckedOut),
            typeof(StockReserved),
            typeof(StockReservationFailed),
            typeof(StockReservationExpired),
            typeof(PaymentSucceeded),
            typeof(PaymentFailed));

        wolverine.PublishIntegrationEvent<OrderSubmitted>();
        wolverine.PublishIntegrationEvent<PaymentRequested>();
        wolverine.PublishIntegrationEvent<OrderPaid>();
        wolverine.PublishIntegrationEvent<OrderCancelled>();
        wolverine.PublishIntegrationEvent<RefundRequested>();
        wolverine.PublishIntegrationEvent<OrderStatusChanged>();
    };
});

builder.Services.AddMigrationOnStartup<OrderingDbContext>(builder.Configuration);
builder.Services.AddValidatorsFromAssemblyContaining<Program>(includeInternalTypes: true);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

OrderEndpoints.Map(app);
app.MapDefaultEndpoints();

await app.RunAsync();

public partial class Program;
