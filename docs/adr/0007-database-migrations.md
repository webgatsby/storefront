# 0007. EF Core migrations; applied on startup only locally

## Context

Applying migrations when the application starts is convenient but unsafe with several replicas
(concurrent migrators) and couples deployment of code with irreversible schema changes.

## Decision

- Schemas are versioned with EF Core migrations, generated from a design-time factory so tooling
  does not need a running environment.
- `Database:MigrateOnStartup=true` (set by the AppHost and by tests) runs migrations in a hosted
  service *before* the app accepts requests. It is off by default.
- In a deployed environment migrations run as a separate pipeline step (`dotnet ef migrations bundle`
  or idempotent SQL scripts) before the new version rolls out, and schema changes follow
  expand/contract so old and new versions can run side by side.

## Consequences

- Locally and in tests the system is self-contained.
- Production rollout needs one extra pipeline step, which is the point.
