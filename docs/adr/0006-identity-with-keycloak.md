# 0006. Keycloak for identity; every service validates tokens

## Context

Authentication, password storage, account recovery and token issuance are security-critical and
undifferentiated. Writing them is risk without benefit.

## Decision

- Keycloak issues OIDC/OAuth2 tokens. The realm (roles, clients, local users) is imported from
  `src/AppHost/Storefront.AppHost/Realms`.
- Access tokens carry the audience `storefront-api` and a flat `roles` claim (protocol mappers in the
  realm), so services need no Keycloak-specific claim parsing.
- Every service validates the JWT itself (issuer, audience, signature). The gateway also validates
  and applies coarse policies, but it is not the security boundary: internal traffic is not trusted
  just because it is internal.
- Authorization policies: `customer` (any authenticated user), `admin` (role). Access to another
  buyer's order returns 404, not 403, to avoid revealing that it exists.

## Consequences

- Password grant is enabled on the public client for local tooling and automated tests only; a real
  deployment would use authorization code with PKCE (also enabled) and disable direct grants.
- Keycloak listens on a fixed port locally because the issuer URL must be identical for clients and
  services.
