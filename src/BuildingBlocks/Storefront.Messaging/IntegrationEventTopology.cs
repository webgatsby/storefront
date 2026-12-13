using System.Text.RegularExpressions;
using Wolverine;
using Wolverine.RabbitMQ;

namespace Storefront.Messaging;

/// <summary>
/// Broker topology, explicit rather than conventional so it can be read in one place:
/// every integration event type gets its own fanout exchange, and every consuming service owns
/// one queue bound to the exchanges of the events it handles. Adding a subscriber never
/// touches the publisher.
/// </summary>
public static partial class IntegrationEventTopology
{
    public static string ExchangeFor(Type eventType) =>
        "storefront." + KebabCaseBoundary().Replace(eventType.Name, "$1-$2").ToLowerInvariant();

    public static RabbitMqSubscriberConfiguration PublishIntegrationEvent<TEvent>(this WolverineOptions wolverine) =>
        wolverine.PublishMessage<TEvent>()
            .ToRabbitExchange(ExchangeFor(typeof(TEvent)), exchange => exchange.ExchangeType = ExchangeType.Fanout);

    public static RabbitMqListenerConfiguration ListenToIntegrationEvents(
        this WolverineOptions wolverine,
        string queueName,
        params Type[] eventTypes) =>
        wolverine.ListenToRabbitQueue(queueName, queue =>
        {
            foreach (var eventType in eventTypes)
            {
                queue.BindExchange(ExchangeFor(eventType));
            }
        });

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex KebabCaseBoundary();
}
