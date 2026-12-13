# Load test results

Scripts live in [`/load`](../../load). They run with [k6](https://k6.io):

```bash
k6 run load/catalog-browse.js -e BASE_URL=http://localhost:5101   # Catalog directly
k6 run load/catalog-browse.js                                       # through the gateway
```

## Catalog read path, 2026-12-13

| Setting | Value |
| --- | --- |
| Machine | 2 vCPU, 7 GB RAM; every container and service on the same host |
| Build | Debug, started with `aspire run` |
| Load | 200 iterations/s for 60 s (each iteration = one search page + one product detail) |
| Target | `catalog-api` directly (the gateway's per-client rate limiter would reject a single-IP load generator) |

| Request | Requests | Errors | p50 | p95 | max |
| --- | --- | --- | --- | --- | --- |
| Search + filter page (`GET /products?search=…`) | 22,316 | 0 | 1.48 ms | 3.86 ms | 33 ms |
| Product details (`GET /products/{id}`, cached) | 22,317 | 0 | 0.36 ms | 1.72 ms | 16 ms |

Both are well under the targets in the k6 thresholds (p95 < 100 ms for lists, < 50 ms for details).
Product details are served from HybridCache, so after warm-up they rarely touch PostgreSQL;
the list query uses the GIN full-text index and the `(Name, Id)` keyset index.

Through the gateway, the same single-IP load is cut by the token-bucket rate limiter after the
first burst (HTTP 429 with `Retry-After`), which is the intended behaviour.
