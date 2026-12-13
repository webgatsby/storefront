using System.Reflection;
using JasperFx.CodeGeneration.Model;
using JasperFx.Resources;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.ErrorHandling;
using Wolverine.Postgresql;
using Wolverine.RabbitMQ;

namespace Storefront.Messaging;

public sealed class MessagingOptions
{
    /// <summary>
    /// Name of the PostgreSQL connection string holding the durable inbox/outbox tables.
    /// <c>null</c> means fire-and-forget messaging without durability (see ADR 0004).
    /// </summary>
    public string? DurableStorageConnectionName { get; set; }

    /// <summary>Enlists EF Core in the outbox (<c>IDbContextOutbox&lt;T&gt;</c>). Requires durable storage.</summary>
    public bool UseEntityFrameworkCore { get; set; }

    public Action<WolverineOptions> Configure { get; set; } = _ => { };
}

public static class MessagingExtensions
{
    /// <summary>Aspire resource name of the message broker.</summary>
    public const string BrokerResource = "rabbitmq";

    private const string EnvelopeSchema = "wolverine";

    /// <summary>
    /// Integration events travel through RabbitMQ. When durable storage is configured, every incoming
    /// message goes through an inbox and every outgoing one through an outbox in the service's own
    /// database, which gives at-least-once delivery without distributed transactions.
    /// </summary>
    public static TBuilder AddStorefrontMessaging<TBuilder>(this TBuilder builder, Action<MessagingOptions> configure)
        where TBuilder : IHostApplicationBuilder
    {
        var options = new MessagingOptions();
        configure(options);

        builder.UseWolverine(wolverine =>
        {
            wolverine.ServiceName = builder.Environment.ApplicationName;

            // UseWolverine is called from this library, so Wolverine would otherwise scan it for handlers
            // instead of the service. The host's application name is the service's assembly, tests included.
            wolverine.ApplicationAssembly = Assembly.Load(new AssemblyName(builder.Environment.ApplicationName));

            // Services keep their implementations internal; let Wolverine resolve those from the container
            // instead of requiring public types for its generated constructors.
            wolverine.ServiceLocationPolicy = ServiceLocationPolicy.AlwaysAllowed;

            wolverine.UseRabbitMqUsingNamedConnection(BrokerResource)
                .AutoProvision()
                .UseQuorumQueues();

            if (options.DurableStorageConnectionName is { } connectionName)
            {
                wolverine.PersistMessagesWithPostgresqlUsingNamedConnection(connectionName, EnvelopeSchema);
                wolverine.Policies.UseDurableInboxOnAllListeners();
                wolverine.Policies.UseDurableOutboxOnAllSendingEndpoints();

                if (options.UseEntityFrameworkCore)
                {
                    wolverine.UseEntityFrameworkCoreTransactions();
                }
            }

            // Service-specific rules first: Wolverine applies the first rule that matches.
            options.Configure(wolverine);
            ConfigureErrorHandling(wolverine);
        });

        builder.Services.AddResourceSetupOnStartup();
        return builder;
    }

    /// <summary>
    /// Transient faults are retried in-process with a short cooldown, then rescheduled with growing
    /// delays; whatever still fails lands in the dead-letter queue for manual inspection.
    /// </summary>
    private static void ConfigureErrorHandling(WolverineOptions wolverine)
    {
        wolverine.OnException<NpgsqlException>()
            .Or<TimeoutException>()
            .RetryWithCooldown(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(1))
            .Then.ScheduleRetry(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2))
            .Then.MoveToErrorQueue();

        wolverine.OnAnyException()
            .RetryTimes(3)
            .Then.MoveToErrorQueue();
    }
}
