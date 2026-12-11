# Layered Backend Architecture

## Approved design

The user approved option 1: adopt the reference service's three production layers and four test projects, retaining the existing `BackendCourse` prefix. This is a structural refactor, not a new authentication implementation.

## Production projects

- **Api** owns MVC controllers, HTTP request/response contracts and validation, cookies, authentication handler, browser-security middleware, startup validation, and the composition root.
- **Application** owns registration and login use cases, entities, result models, options, audit policy, email normalization, and service/repository/security/email interfaces.
- **Infrastructure** implements PostgreSQL persistence, migrations, row locking, transactions, SMTP delivery, BCrypt/challenge cryptography, JWT, and cached failed-login limits.

Api references Application and Infrastructure. Infrastructure references Application. Application does not depend on either outer layer or persistence/security vendor packages. There is no separate Domain project and no generic repository.

Controllers call application service interfaces. Application services call explicit repository and external-service interfaces. Repositories execute the existing PostgreSQL queries using one scoped DbContext; an application transaction contract preserves the existing transaction boundaries.

## Behavior and persistence invariants

Keep all current routes, payloads, status codes, validation, cookies, CSRF and HTTPS rules, forwarded-header trust, configuration keys, audit events, rate limits, and cancellation behavior.

Preserve migration IDs and database schema. Registration retains unique-email race recovery, row-locked confirmation/resend, and conditional activation that cannot override a concurrent block/deletion. Login retains user-before-challenge lock ordering, cooldown rechecks under locks, previous-challenge save before replacement, signing before commit, and email delivery after commit. Unknown-account password verification still uses an eagerly prepared BCrypt dummy hash.

## Tests

Retain xUnit and current testing dependencies rather than copying NUnit or adding mocking libraries.

- **Application.Tests:** normalization, isolated service behavior using handwritten doubles, and dependency-boundary checks.
- **Infrastructure.Tests:** security helpers, JWT, failed-login cache, PostgreSQL repositories/migrations, and unchanged EF model verification.
- **Api.Tests:** isolated controller mappings, HTTP contract validation, configuration validation, and dependency-error handling.
- **Api.IntegrationTests:** existing real-HTTP scenarios through WebApplicationFactory against PostgreSQL Testcontainers, including startup, cookies, CSRF, challenges, concurrency, rate limits, and audit behavior.

All 234 existing test cases must remain represented and passing; new tests protect newly introduced boundaries.

## Operational scope

Update solution references, Docker/Compose paths, run commands, README, and CLAUDE.md for explicit `.Api` naming. Keep .NET 10, PostgreSQL, current dependencies, and existing development ports. Do not copy private NKV platform packages, tenant routing, its database-first/no-migration convention, or unrelated business features.

The baseline passed 234 tests. NuGet reported the pre-existing high-severity Microsoft.Bcl.Cryptography 10.0.2 advisory GHSA-jhxf-6qff-p2jg; dependency remediation is outside this architecture-only change. Do not commit or push unless the user asks.
