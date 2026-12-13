using Catalog.Api;
using Catalog.Api.Data;
using Catalog.Api.Features.Categories;
using Catalog.Api.Features.Products;
using Catalog.Api.Grpc;
using FluentValidation;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;
using Storefront.Contracts.Events;
using Storefront.Messaging;
using Storefront.ServiceDefaults;
using Storefront.ServiceDefaults.Data;
using Storefront.ServiceDefaults.Security;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddStorefrontAuthentication();

builder.Services.AddOptions<CatalogSettings>()
    .BindConfiguration(CatalogSettings.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<CatalogSettings>>().Value);

builder.AddNpgsqlDbContext<CatalogDbContext>("catalog-db");
builder.AddRedisDistributedCache("redis");
builder.Services.AddHybridCache(options => options.DefaultEntryOptions = new HybridCacheEntryOptions
{
    Expiration = TimeSpan.FromMinutes(10),
    LocalCacheExpiration = TimeSpan.FromMinutes(1),
});

builder.AddStorefrontMessaging(messaging =>
{
    messaging.DurableStorageConnectionName = "catalog-db";
    messaging.UseEntityFrameworkCore = true;
    messaging.Configure = wolverine =>
        wolverine.PublishIntegrationEvent<ProductCreated>();
});

builder.Services.AddMigrationOnStartup<CatalogDbContext>(builder.Configuration);
builder.Services.AddDataSeeder<CatalogDbContext, SampleDataSeeder>();

builder.Services.AddValidatorsFromAssemblyContaining<Program>(includeInternalTypes: true);
builder.Services.AddGrpc();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

var catalog = app.MapGroup("/api/catalog").WithTags("Catalog");
GetProducts.Map(catalog);
GetProductById.Map(catalog);
CreateProduct.Map(catalog);
UpdateProduct.Map(catalog);
DiscontinueProduct.Map(catalog);
GetCategories.Map(catalog);
CreateCategory.Map(catalog);

app.MapGrpcService<ProductPricingService>();
app.MapDefaultEndpoints();

await app.RunAsync();

public partial class Program;
