using Notification.Api;
using Storefront.Contracts.Events;
using Storefront.Messaging;
using Storefront.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddSingleton(SmtpSettings.FromConnectionString(
    builder.Configuration.GetConnectionString("mailpit"),
    builder.Configuration["Notification:From"] ?? "orders@storefront.local"));
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();

// No business data here: the database only holds the inbox that de-duplicates deliveries.
builder.AddStorefrontMessaging(messaging =>
{
    messaging.DurableStorageConnectionName = "notification-db";
    messaging.Configure = wolverine =>
        wolverine.ListenToIntegrationEvents("notification", typeof(OrderStatusChanged));
});

var app = builder.Build();

app.UseExceptionHandler();
app.MapDefaultEndpoints();

await app.RunAsync();

public partial class Program;
