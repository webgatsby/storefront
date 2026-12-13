# 0008. gRPC for the one synchronous call

## Context

Basket must not trust prices sent by the client and needs the current price and availability at the
moment of checkout. Replicating prices into Basket via events would make checkout depend on
replication lag for the one value that must be exact.

## Decision

- Basket calls Catalog's internal gRPC API (`ProductPricing`, `catalog.proto`) when items are added and
  at checkout. Prices travel as `units + nanos` instead of `double` to avoid rounding errors.
- Catalog exposes gRPC on a separate HTTP/2-only endpoint; it is not routed by the gateway.
- The call goes through the standard resilience pipeline (timeout, retry, circuit breaker) and
  service discovery. When Catalog is unavailable after retries, Basket answers 503 with a clear
  problem detail instead of failing with 500.

## Consequences

- Checkout availability depends on Catalog availability. Accepted: selling at an unknown price is
  worse than asking the buyer to retry.
- The proto file is part of the published contracts alongside the integration events.
