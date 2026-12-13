# 0001. Service boundaries follow business capabilities; one database per service

## Context

A shop has a handful of capabilities that change for different reasons and at different rates:
the assortment (Catalog), what a buyer intends to buy (Basket), the commitment to buy (Ordering),
physical stock (Inventory), money (Payment) and customer communication (Notification).
Splitting by entity ("ProductService", "UserService") would make every use case cross several
services synchronously, which is a distributed monolith.

## Decision

- One service per capability above, plus an API gateway. Identity is not written in-house (ADR 0006).
- Each service owns its data. PostgreSQL schemas/databases are never shared and no service reads
  another service's tables. Locally all databases live on one PostgreSQL server for convenience only.
- Services exchange integration events (ADR 0002). The only synchronous call between services is
  Basket asking Catalog for authoritative prices (ADR 0008).
- Data needed from another service is copied at the moment it matters: an order line stores the
  product name and price at checkout; Inventory keeps its own product name for its stock records.

## Consequences

- Services can be deployed, scaled and changed independently; a Payment outage does not stop
  checkout, it delays payment.
- Consistency between services is eventual. Every flow that spans services must tolerate
  duplicates, reordering and delays (ADR 0004, ADR 0005).
- Some data is duplicated on purpose. That is the price of autonomy, not a modelling error.
- An architecture test fails the build if one service project references another.
