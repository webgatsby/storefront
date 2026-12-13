# 0004. Transactional outbox, durable inbox, idempotent handlers

## Context

"Save to the database, then publish to the broker" loses events when the process dies between the
two steps; "publish, then save" announces things that never happened. Brokers redeliver, so every
consumer will eventually see a message twice.

## Decision

- **Outbox.** Services with a database write outgoing events into Wolverine's envelope tables in the
  same EF Core transaction as their data (`IDbContextOutbox<T>`); a relay sends them after commit.
- **Inbox.** Every listener is durable: an incoming envelope is stored before handling and marked
  handled afterwards, which removes broker-level duplicates.
- **Business idempotency** on top, because the inbox cannot catch a crash between commit and ack:
  - the checkout id is the order id, so a repeated `BasketCheckedOut` is ignored;
  - the order aggregate treats an already-applied transition as a no-op;
  - Inventory stores one reservation per order and repeats its answer on redelivery;
  - Payment keeps one payment per order (unique index) and passes the order id to the provider as
    an idempotency key.
- **Basket has no database**, so no outbox. It claims the client's `Idempotency-Key` atomically in
  Redis (`SET NX`), publishes with a broker confirm, and only then deletes the basket. On failure it
  releases the key and keeps the basket, so the client can retry. A duplicate publish is harmless
  because of the first bullet above.
- Inventory retries optimistic-concurrency conflicts in a fresh DI scope, so a retry never reuses a
  stale `DbContext` or publishes the same event twice.

## Consequences

- Delivery is at-least-once end to end; correctness relies on idempotency, which is covered by tests
  that deliver the same message twice.
- Wolverine's tables live in a `wolverine` schema in each service database and are created on startup.
