# 0011. Aspire for local orchestration and end-to-end tests

## Context

Running seven services, PostgreSQL, Redis, RabbitMQ, Keycloak and an SMTP sink by hand, with the right
connection strings, is the main obstacle to trying the system and to testing it end to end.

## Decision

- An Aspire AppHost describes the whole system in C#. `aspire run` starts containers and services,
  wires connection strings and service discovery, and opens a dashboard with logs, traces and metrics.
- `ServiceDefaults` gives every service the same telemetry (OpenTelemetry, OTLP), health checks
  (`/health` readiness, `/alive` liveness), resilient HTTP clients and problem details.
- End-to-end tests start the real AppHost with `Aspire.Hosting.Testing`.
- Container images are built by the .NET SDK (`PublishContainer`) on chiseled, non-root base images;
  no Dockerfiles to maintain.

## Consequences

- The Aspire CLI is required to build the AppHost (Aspire 13.5+ requirement) and is installed in CI.
- Aspire is a development-time orchestrator; production deployment would be generated manifests
  (Helm/Kubernetes, `aspire publish`) and is outside the scope of this repository.
