using Storefront.Gateway;
using Storefront.ServiceDefaults;
using Storefront.ServiceDefaults.Security;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddStorefrontAuthentication();
builder.AddGatewayRateLimiting();

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapReverseProxy();
app.MapDefaultEndpoints();

await app.RunAsync();
