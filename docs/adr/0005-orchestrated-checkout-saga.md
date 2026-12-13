# 0005. Checkout is an orchestrated saga owned by Ordering

## Context

Checkout spans Ordering, Inventory and Payment and must end in exactly one of two states: paid with
stock written off, or cancelled with stock released and money returned. With choreography the flow
is spread across three services and nobody owns the outcome.

## Decision

Ordering orchestrates. The saga state is the order itself; there is no separate saga table.

```
BasketCheckedOut → Order Submitted ──OrderSubmitted──▶ Inventory
StockReserved    → StockReserved  ──PaymentRequested──▶ Payment
PaymentSucceeded → Paid           ──OrderPaid──▶ Inventory (write-off), Notification
Failures         → Cancelled      ──OrderCancelled──▶ Inventory (release / restock)
```

Compensations and races handled explicitly in the aggregate:

| Situation | Reaction |
| --- | --- |
| Not enough stock | Cancel; nothing was reserved (Inventory reserves all lines or none) |
| Payment declined | Cancel → release reservation |
| Reservation expired before payment (15 min TTL) | Cancel → nothing to release |
| Payment arrives after cancellation | `RefundRequested` |
| Reservation arrives after cancellation | Re-publish `OrderCancelled` so Inventory releases it |
| Paid order cancelled by buyer | Cancel → restock and refund |

## Consequences

- One place to read and test the whole flow (`Order`, `OrderSagaHandler`); the race conditions are
  unit-tested on the aggregate without any infrastructure.
- Ordering knows the other participants' events. Inventory and Payment know nothing about the saga.
- Clients see eventual consistency: checkout returns `202 Accepted` with the order id, and the order
  appears and progresses within a second or two.
