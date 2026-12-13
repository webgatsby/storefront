# Architecture decision records

Each record captures one decision, the alternatives considered and what it costs. Format: [Michael Nygard](https://cognitect.com/blog/2011/11/15/documenting-architecture-decisions).

| # | Decision | Status |
| --- | --- | --- |
| [0001](0001-service-boundaries-and-data-ownership.md) | Service boundaries follow business capabilities; one database per service | Accepted |
| [0002](0002-asynchronous-integration-with-wolverine.md) | Integration through RabbitMQ with Wolverine | Accepted |
| [0003](0003-architecture-style-per-service.md) | Internal architecture matches domain complexity | Accepted |
| [0004](0004-outbox-inbox-and-idempotency.md) | Transactional outbox, durable inbox, idempotent handlers | Accepted |
| [0005](0005-orchestrated-checkout-saga.md) | Checkout is an orchestrated saga owned by Ordering | Accepted |
| [0006](0006-identity-with-keycloak.md) | Keycloak for identity; every service validates tokens | Accepted |
| [0007](0007-database-migrations.md) | EF Core migrations; applied on startup only locally | Accepted |
| [0008](0008-grpc-for-the-synchronous-price-check.md) | gRPC for the one synchronous call | Accepted |
| [0009](0009-no-mediator-no-mapper.md) | No MediatR, no AutoMapper | Accepted |
| [0010](0010-keyset-pagination.md) | Keyset pagination for every list | Accepted |
| [0011](0011-aspire-for-local-orchestration-and-tests.md) | Aspire for local orchestration and end-to-end tests | Accepted |
