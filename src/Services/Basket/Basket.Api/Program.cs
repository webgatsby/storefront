using Basket.Api.Domain;
using Basket.Api.Features;
using Basket.Api.Infrastructure;
using FluentValidation;
using Storefront.Contracts.Events;
using Storefront.Contracts.Grpc.Catalog;
using Storefront.Messaging;
using Storefront.ServiceDefaults;
using Storefront.ServiceDefaults.Security;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddStorefrontAuthentication();

builder.AddRedisClient("redis");
builder.Services.AddSingleton<IBasketRepository, RedisBasketRepository>();
builder.Services.AddSingleton<ICheckoutIdempotencyStore, RedisCheckoutIdempotencyStore>();

// Resilience (timeouts, retries, circuit breaker) and service discovery come from ConfigureHttpClientDefaults.
// "_grpc" selects Catalog's HTTP/2-only endpoint.
builder.Services.AddGrpcClient<ProductPricing.ProductPricingClient>(options =>
    options.Address = new Uri(builder.Configuration["Services:Catalog"] ?? "http://_grpc.catalog-api"));
builder.Services.AddScoped<ICatalogPricing, GrpcCatalogPricing>();
builder.Services.AddScoped<CheckoutService>();

builder.AddStorefrontMessaging(messaging => messaging.Configure = wolverine =>
    // No local database, so no outbox: wait for the broker's publisher confirm instead.
    wolverine.PublishIntegrationEvent<BasketCheckedOut>().SendInline());

builder.Services.AddValidatorsFromAssemblyContaining<Program>(includeInternalTypes: true);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

BasketEndpoints.Map(app);
app.MapDefaultEndpoints();

await app.RunAsync();

public partial class Program;
