using FluentValidation;
using Inventory.Api;
using Inventory.Api.Data;
using Inventory.Api.Domain;
using Inventory.Api.Endpoints;
using Storefront.Contracts.Events;
using Storefront.Messaging;
using Storefront.ServiceDefaults;
using Storefront.ServiceDefaults.Data;
using Storefront.ServiceDefaults.Security;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddStorefrontAuthentication();

builder.Services.AddOptions<InventorySettings>()
    .BindConfiguration(InventorySettings.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.AddNpgsqlDbContext<InventoryDbContext>("inventory-db");

builder.AddStorefrontMessaging(messaging =>
{
    messaging.DurableStorageConnectionName = "inventory-db";
    messaging.UseEntityFrameworkCore = true;
    messaging.Configure = wolverine =>
    {
        wolverine.ListenToIntegrationEvents(
            "inventory",
            typeof(ProductCreated),
            typeof(OrderSubmitted),
            typeof(OrderPaid),
            typeof(OrderCancelled));

        wolverine.PublishIntegrationEvent<StockReserved>();
        wolverine.PublishIntegrationEvent<StockReservationFailed>();
        wolverine.PublishIntegrationEvent<StockReservationExpired>();
    };
});

builder.Services.AddMigrationOnStartup<InventoryDbContext>(builder.Configuration);
builder.Services.AddSingleton<StockLedger>();
builder.Services.AddHostedService<ReservationExpiryWorker>();
builder.Services.AddValidatorsFromAssemblyContaining<Program>(includeInternalTypes: true);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

StockEndpoints.Map(app);
app.MapDefaultEndpoints();

await app.RunAsync();

public partial class Program;
