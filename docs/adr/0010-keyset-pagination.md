# 0010. Keyset pagination for every list

## Context

`OFFSET/LIMIT` gets slower with every page because the database still reads the skipped rows, and
it skips or duplicates rows when data changes between page requests.

## Decision

- Lists are paged by a cursor that encodes the last row's sort key:
  products by `(Name, Id)`, a buyer's orders by `(CreatedAt DESC, Id DESC)`.
- Queries use PostgreSQL row-value comparison (`(a, b) > (@a, @b)`) backed by a composite index.
- The API fetches `limit + 1` rows to know whether there is a next page, so no `COUNT(*)` is needed.
- Cursors are opaque base64url strings; malformed cursors are a validation error.

## Consequences

- Constant cost per page regardless of depth; stable results while data changes.
- No "jump to page 37". Acceptable for infinite scroll and API clients.
