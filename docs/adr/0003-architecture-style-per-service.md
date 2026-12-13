# 0003. Internal architecture matches domain complexity

## Context

Applying the same layered "clean architecture" template to every service produces four projects and
a dozen abstractions for what is sometimes a CRUD table. Applying CRUD to Ordering would scatter its
state machine across endpoints and message handlers.

## Decision

| Service | Style | Why |
| --- | --- | --- |
| Ordering | DDD aggregate, Domain / Application / Infrastructure / Api projects, CQRS (EF Core writes, Dapper reads) | The order life cycle has real invariants and races (late payments, cancellations after reservation) |
| Inventory | Transaction scripts over two tables, optimistic concurrency | The rule is arithmetic on quantities; the hard part is concurrency, not modelling |
| Catalog | Vertical slices: one file per use case with request, validator and handler | Reads and simple writes; every feature is independent |
| Basket | Small model + Redis | A temporary document keyed by buyer |
| Payment, Notification | Single message handlers | Adapters around external systems |

## Consequences

- A reader sees immediately where the business rules are.
- Ordering pays for its layers with more code; architecture tests make sure the domain stays free of
  EF Core, Wolverine and ASP.NET, and the application layer free of infrastructure.
- Patterns are not uniform across the repository on purpose.
