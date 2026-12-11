# Layered Architecture Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Match the reference service's three production layers and four test projects without changing the authentication API or database schema.

**Architecture:** Api references Application and Infrastructure. Infrastructure references Application; Application never references Infrastructure, EF Core, Npgsql, MailKit, BCrypt, or JWT packages. Application owns entities, use cases, repository interfaces, and external-service interfaces. Infrastructure implements persistence, transaction, SMTP, password/challenge cryptography, JWT, and failed-login cache adapters.

**Tech Stack:** Existing .NET 10, ASP.NET Core MVC, EF Core/PostgreSQL, xUnit, and PostgreSQL Testcontainers. Keep existing package versions and security behavior.

---

## Approved scope and invariants

- Keep the `BackendCourse` prefix.
- Production projects: `.Api`, `.Application`, `.Infrastructure` under `src/`.
- Test projects: `.Application.Tests`, `.Infrastructure.Tests`, `.Api.Tests`, `.Api.IntegrationTests` under `tests/`.
- Keep endpoints, HTTP DTOs, cookie behavior, anti-CSRF protections, validation, audit events, throttling, OTP limits, magic-link behavior, and cancellation semantics.
- Keep all migration IDs, SQL table/column/index names, row-lock ordering, transaction boundaries, partial unique-index save ordering, and activation's conditional update.
- Preserve every existing test; classify tests by what they exercise, not their previous directory.
- Keep xUnit instead of introducing the reference project's NUnit/mock/assertion dependencies.
- No commits or dependency upgrades without a separate user request.

## File responsibilities

- `src/BackendCourse.Api/`: existing HTTP host renamed explicitly; controllers depend on service interfaces.
- `src/BackendCourse.Application/Authentication/`: login service, options, results, audit policy, token/cache interfaces.
- `src/BackendCourse.Application/Registration/`: registration service, options, results, audit policy, service interface.
- `src/BackendCourse.Application/Users/`: user entities/status and email normalization.
- `src/BackendCourse.Application/Security/`: challenge method and password/challenge interfaces.
- `src/BackendCourse.Application/Email/`: sender interfaces.
- `src/BackendCourse.Application/Repositories/`: registration/login repository and transaction contracts.
- `src/BackendCourse.Infrastructure/Persistence/`: existing DbContext, mappings, and migrations.
- `src/BackendCourse.Infrastructure/Repositories/`: EF repository/transaction implementations.
- Infrastructure `Authentication/`, `Security/`, `Email/`: existing integrations plus interface adapters.
- Application tests cover normalization, service branches with explicit test doubles, and layer boundaries.
- Infrastructure tests cover cryptography, JWT/cache, PostgreSQL repositories, migrations, and unchanged-model verification.
- API tests cover isolated HTTP model/configuration/controller behavior.
- API integration tests retain HTTP/PostgreSQL scenarios and supporting fixtures.

### Task 1: Establish independent Application contracts

- [x] Create Application project targeting net10.0 with nullable and implicit usings enabled; reference only Microsoft.Extensions logging/options abstractions required by existing policy code.
- [x] Move entities, options, sender interfaces, challenge enum, audit policy, and email normalizer into Application namespaces.
- [x] Add `ILoginService`, `IRegistrationService`, `ITokenService`, `IFailedLoginLimiter`, `IPasswordHasher`, and `IChallengeSecrets` contracts matching existing public behavior.
- [x] Separate token/result types from infrastructure implementations.
- [x] Add repository contracts with explicit operations, never IQueryable or EF types. Transactions expose async commit/disposal; unit of work exposes begin/save/commit for shared scoped DbContext.

### Task 2: Move use cases behind repository and security interfaces

- [x] Move RegistrationService and LoginService to Application, preserving comments and branch order.
- [x] Replace LINQ/SQL with named repository methods. Keep transaction scopes in use cases where multiple reads/writes must remain atomic.
- [x] Registration repository creation handles unique violations internally: rollback, dispose, clear tracking, confirm conflicting email, rethrow unrelated violations.
- [x] Keep conditional pending-user activation and return count; the service consumes a challenge only when activation succeeds.
- [x] Keep login user-then-challenge locks, double cooldown check, old-challenge save before insert, and sign-before-commit.
- [x] Inject password/token/challenge/cache adapters. Initialize the dummy BCrypt hash at startup, not on the first login request.

### Task 3: Implement Infrastructure adapters

- [x] Reference Application from Infrastructure.
- [x] Implement repository contracts using the original queries and SQL parameters.
- [x] Implement unit of work and transaction wrapper with the same scoped AppDbContext; disposal without commit rolls back.
- [x] Move AppDbContext/migrations under Persistence; preserve migration namespace/assembly and historical model type names.
- [x] Extract current mappings to IEntityTypeConfiguration classes and apply via assembly scanning without schema changes.
- [x] Implement security/token/cache interfaces using current cryptographic implementations, lifetimes, and cache locking behavior.

### Task 4: Rename and wire API host

- [x] Rename existing API directory/csproj to the `.Api` suffix; update namespaces and explicit Application/Infrastructure references.
- [x] Controllers inject application service interfaces; cookie auth injects token interface.
- [x] Update Program registrations for services, repositories, unit of work, and external adapters, preserving singleton/scoped lifetimes.
- [x] Preserve validators, middleware ordering, migration startup behavior, and existing configuration keys.
- [x] Update Docker publish path/entrypoint, Compose Dockerfile path, solution entries, HTTP sample filename, README and CLAUDE commands.

### Task 5: Split tests and protect boundaries

- [x] Move existing tests into four projects with the same xUnit/Testcontainers versions.
- [x] Put all WebApplicationFactory tests in API integration tests with existing support fixtures and test controller.
- [x] Put pure configuration/DTO/controller tests in API tests; pure email-normalization/service tests in Application tests; cryptography/JWT/cache and database tests in Infrastructure tests.
- [x] Add focused tests proving service-level rejection without persistence writes, controller result mapping through service interfaces, PostgreSQL lock/repository behavior, and no pending model changes.
- [x] Add architecture assertions forbidding Infrastructure or persistence/security vendor assembly references in Application, and forbidding API dependencies in Infrastructure.
- [x] Use handwritten test doubles rather than adding a mocking dependency.

### Task 6: Verify and report

- [x] Run `dotnet build BackendCourse.sln --nologo` and fix all errors.
- [x] Run `dotnet test BackendCourse.sln --nologo`; require all 234 original tests plus new tests to pass.
- [x] Run `dotnet format BackendCourse.sln --verify-no-changes --no-restore` and fix introduced formatting errors.
- [x] Inspect project references, migration model checks, stale old paths/namespaces, Docker/Compose paths, and final diff.
- [x] Report actual verification results and the pre-existing NU1903 warning for Microsoft.Bcl.Cryptography 10.0.2. Do not silently broaden scope to upgrade dependencies.
