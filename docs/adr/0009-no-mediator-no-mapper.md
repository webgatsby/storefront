# 0009. No MediatR, no AutoMapper

## Context

MediatR and AutoMapper are common in .NET services and both moved to commercial licences in 2025.
More importantly, in a codebase this size they add indirection without solving a problem: handlers
can be called directly, and mapping is a handful of constructors.

## Decision

- Endpoints call explicit handler classes or static slice handlers; dependencies are visible in the
  signature and navigation in the IDE goes straight to the code.
- Cross-cutting concerns live where the platform already provides hooks: endpoint filters
  (validation), the exception handler (problem details), Wolverine middleware and error policies
  (messaging), OpenTelemetry (tracing).
- Mapping is written by hand. The compiler checks it, and the mapping from domain events to
  integration events (`IntegrationEventMapper`) is deliberately explicit because it is a public contract.

## Consequences

- Slightly more lines of code; no licence questions and no hidden runtime behaviour.
