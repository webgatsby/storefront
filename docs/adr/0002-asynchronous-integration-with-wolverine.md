# 0002. Integration through RabbitMQ with Wolverine

## Context

Services need at-least-once delivery, retries with back-off, dead-lettering, a transactional
outbox and inbox, and distributed tracing across the broker. Writing that on top of the raw
RabbitMQ client is a project of its own. The common .NET choices were MassTransit and Wolverine.
MassTransit moved to a commercial licence with v9; v8 remains open source but only receives fixes.

## Decision

- RabbitMQ is the broker; Wolverine (MIT licence) is the messaging framework.
- Topology is explicit and lives in one file (`IntegrationEventTopology`): one fanout exchange per
  event type, one durable quorum queue per consuming service bound to the exchanges it needs.
  Publishers do not know their subscribers.
- Integration events are immutable records in `Storefront.Contracts`. Their shape and exchange
  names are covered by snapshot tests, so a breaking change cannot slip through unnoticed.
- Error policy: transient faults (database, timeouts) retry in-process, then reschedule with
  growing delays, then go to the dead-letter queue. Services add specific rules (Payment retries
  provider outages for longer).

## Consequences

- The contracts assembly is shared. That is deliberate coupling to a published language, not to
  implementation. Changes are additive; a breaking change would need a new event type.
- Wolverine compiles handler pipelines at startup (runtime compilation package). Startup is a few
  seconds slower; pre-generated code is the option if cold start matters.
- Handlers are found in the service assembly; implementation types can stay internal because
  service location is allowed for generated handlers.
