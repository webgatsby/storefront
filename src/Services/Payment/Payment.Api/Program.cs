using Payment.Api.Data;
using Payment.Api.Domain;
using Storefront.Contracts.Events;
using Storefront.Messaging;
using Storefront.ServiceDefaults;
using Storefront.ServiceDefaults.Data;
using Wolverine.ErrorHandling;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddOptions<PaymentGatewaySettings>()
    .BindConfiguration(PaymentGatewaySettings.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton<IPaymentGateway, SimulatedPaymentGateway>();

builder.AddNpgsqlDbContext<PaymentDbContext>("payment-db");

builder.AddStorefrontMessaging(messaging =>
{
    messaging.DurableStorageConnectionName = "payment-db";
    messaging.UseEntityFrameworkCore = true;
    messaging.Configure = wolverine =>
    {
        wolverine.ListenToIntegrationEvents("payment", typeof(PaymentRequested), typeof(RefundRequested));

        wolverine.PublishIntegrationEvent<PaymentSucceeded>();
        wolverine.PublishIntegrationEvent<PaymentFailed>();
        wolverine.PublishIntegrationEvent<PaymentRefunded>();

        // Provider outages are expected: back off progressively instead of failing the order.
        wolverine.OnException<PaymentProviderUnavailableException>()
            .RetryWithCooldown(TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(1))
            .Then.ScheduleRetry(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30))
            .Then.MoveToErrorQueue();
    };
});

builder.Services.AddMigrationOnStartup<PaymentDbContext>(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.MapDefaultEndpoints();

await app.RunAsync();

public partial class Program;
