# Storefront

An online shop backend built as a set of .NET 10 microservices: catalog, basket, ordering,
inventory, payment and notifications behind an API gateway, integrated through RabbitMQ with a
transactional outbox and an orchestrated checkout saga.

[![CI](../../actions/workflows/ci.yml/badge.svg)](../../actions/workflows/ci.yml)

## Highlights

- **Checkout saga with compensations.** Ordering orchestrates Inventory and Payment. Out-of-stock,
  declined cards, reservations that expire before payment, payments that arrive after cancellation,
  cancellations of paid orders: each path ends consistently. See [ADR 0005](docs/adr/0005-orchestrated-checkout-saga.md).
- **No lost or duplicated effects.** Transactional outbox and durable inbox in every service with a
  database, plus business-level idempotency (checkout `Idempotency-Key`, one reservation and one
  payment per order). See [ADR 0004](docs/adr/0004-outbox-inbox-and-idempotency.md).
- **Concurrency handled, not hoped for.** Optimistic concurrency on PostgreSQL `xmin`; a test fires 20
  parallel orders at 10 units of stock and expects exactly 10 reservations.
- **Architecture sized to the problem.** A DDD aggregate where the rules are (Ordering), transaction
  scripts for stock arithmetic, vertical slices for the catalog. See [ADR 0003](docs/adr/0003-architecture-style-per-service.md).
- **Observable by default.** OpenTelemetry traces follow one order through HTTP, gRPC and RabbitMQ;
  business metrics for orders; health checks for orchestrators.
- **Tested at every level.** Domain unit tests, integration tests against real PostgreSQL and Redis
  (Testcontainers), architecture rules, contract snapshots, and end-to-end tests that start the whole
  system with Aspire.

## Architecture

```mermaid
flowchart LR
    client([Client]) -->|HTTPS + JWT| gateway[API Gateway<br/>YARP, rate limiting]
    client -.->|OIDC| keycloak[(Keycloak)]

    gateway --> catalog[Catalog]
    gateway --> basket[Basket]
    gateway --> ordering[Ordering]
    gateway --> inventory[Inventory]

    basket -->|gRPC: current prices| catalog

    catalog --- catalogDb[(PostgreSQL)]
    catalog --- redis[(Redis)]
    basket --- redis
    ordering --- orderingDb[(PostgreSQL)]
    inventory --- inventoryDb[(PostgreSQL)]
    payment[Payment] --- paymentDb[(PostgreSQL)]
    notification[Notification] --- notificationDb[(PostgreSQL<br/>inbox only)]
    notification -->|SMTP| mail[(MailPit)]

    catalog <-->|events| bus{{RabbitMQ}}
    basket --> bus
    ordering <--> bus
    inventory <--> bus
    payment <--> bus
    bus --> notification
```

| Service | Responsibility | Style | Storage |
| --- | --- | --- | --- |
| [Catalog](src/Services/Catalog) | Products, categories, full-text search, internal pricing API | Vertical slices | PostgreSQL, HybridCache (memory + Redis) |
| [Basket](src/Services/Basket) | Baskets, idempotent checkout | Small model | Redis |
| [Ordering](src/Services/Ordering) | Order life cycle, checkout saga | DDD + CQRS (EF Core / Dapper) | PostgreSQL |
| [Inventory](src/Services/Inventory) | Stock, reservations with TTL | Transaction scripts | PostgreSQL |
| [Payment](src/Services/Payment) | Charges and refunds through a provider port | Message handlers | PostgreSQL |
| [Notification](src/Services/Notification) | Buyer emails on status changes | Message handler | Inbox only |
| [Gateway](src/Gateway) | Routing, early token check, per-client rate limiting | YARP | — |

### Checkout

```mermaid
sequenceDiagram
    autonumber
    actor Buyer
    participant B as Basket
    participant O as Ordering
    participant I as Inventory
    participant P as Payment
    participant N as Notification

    Buyer->>B: POST /checkout (Idempotency-Key)
    B->>B: claim key, price via Catalog (gRPC)
    B-)O: BasketCheckedOut
    B-->>Buyer: 202 Accepted {orderId}
    O-)I: OrderSubmitted
    O-)N: OrderStatusChanged (Submitted)
    alt stock available
        I-)O: StockReserved (expires in 15 min)
        O-)P: PaymentRequested
        alt approved
            P-)O: PaymentSucceeded
            O-)I: OrderPaid (write off stock)
            O-)N: OrderStatusChanged (Paid)
        else declined
            P-)O: PaymentFailed
            O-)I: OrderCancelled (release stock)
            O-)N: OrderStatusChanged (Cancelled)
        end
    else out of stock
        I-)O: StockReservationFailed
        O-)N: OrderStatusChanged (Cancelled)
    end
```

## Running locally

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/download), Docker, and the
[Aspire CLI](https://aspire.dev) (`dotnet tool install -g Aspire.Cli`).

```bash
aspire run
```

This starts PostgreSQL, Redis, RabbitMQ, Keycloak, MailPit and all services, applies migrations and
seeds a sample catalog with stock. The Aspire dashboard (URL printed in the console) shows every
resource with its logs, traces and metrics.

| What | Where |
| --- | --- |
| API gateway | http://localhost:5100 |
| OpenAPI / Scalar per service | `/scalar` on each service (Development only) |
| Keycloak | https://localhost:8080 (realm `storefront`) |
| Sent emails | MailPit UI, link in the dashboard |

Local users: `alice` / `alice` and `bob` / `bob` (customers), `manager` / `manager` (admin).

[`docs/requests.http`](docs/requests.http) walks through login, search, basket, checkout and order
tracking. The simulated payment provider declines amounts above 1000 and fails 10% of calls
transiently, so retries and the decline path are visible in the traces.

## Tests

```bash
dotnet test --solution Storefront.slnx --filter-not-trait "Category=EndToEnd" --ignore-exit-code 8   # needs Docker
dotnet test --project tests/Storefront.EndToEnd.Tests   # whole system via Aspire
```

| Project | What it checks |
| --- | --- |
| `Ordering.Domain.Tests` | Order state machine, race conditions, money, event mapping. No infrastructure. |
| `*.Api.Tests` | Each service in memory against real PostgreSQL / Redis. Outgoing events asserted with Wolverine tracked sessions. |
| `Architecture.Tests` | Layer dependencies, no references between services, immutable contracts. |
| `Contracts.Tests` | Snapshot of every integration event and exchange name: a contract change is a reviewed diff. |
| `Storefront.EndToEnd.Tests` | Real tokens from Keycloak, real broker: buy, decline, authorization. |

Load test scripts are in [`load`](load); results are in [`docs/load`](docs/load/README.md).

## Repository layout

```text
src/
  AppHost/            Aspire application model: the whole system in one file
  BuildingBlocks/     ServiceDefaults (telemetry, health, auth, problem details), Messaging, Contracts, Common
  Gateway/            YARP gateway
  Services/           One folder per service
tests/                Unit, integration, architecture, contract and end-to-end tests
docs/adr/             Architecture decision records
load/                 k6 scripts
```

## Engineering practices

- `TreatWarningsAsErrors`, nullable reference types, recommended .NET analyzers and code style enforced
  in the build; `dotnet format --verify-no-changes` in CI.
- Central package management with transitive pinning (used to pin a patched transitive dependency).
- CI builds, lints and runs all tests on every push; end-to-end tests run in a separate job. Tagged
  releases publish chiseled, non-root container images to GHCR and scan them with Trivy. CodeQL and
  Dependabot run on a schedule.
- Errors follow RFC 9457 problem details with a trace id; expected failures are `Result` values,
  exceptions are reserved for faults.

## Production gaps

Things deliberately left out of this repository and how they would be handled:

- **Deployment.** Kubernetes manifests or Helm charts generated from the Aspire model; migrations as a
  pipeline step before rollout ([ADR 0007](docs/adr/0007-database-migrations.md)).
- **Real payment provider.** `IPaymentGateway` is the port; an adapter would pass the order id as the
  provider's idempotency key and receive webhooks for asynchronous confirmations.
- **Secrets.** Local secrets come from Aspire; deployed services would read them from a vault.
- **Front end.** The APIs are complete; a web client would use authorization code + PKCE (already
  enabled on the Keycloak client).
- **Event versioning.** Contracts only change additively today; a breaking change would introduce a
  new event type and run both in parallel during migration.
