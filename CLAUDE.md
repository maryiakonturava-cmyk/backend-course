# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Development commands

Requires .NET 10 SDK (`global.json` pins 10.0.402 with `latestFeature` roll-forward).

```bash
dotnet build FEDept.BackendCourse.GroupA1.Api.Template.sln
dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln
dotnet test tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests --filter FullyQualifiedName~GetHealth_ReturnsOk
dotnet format FEDept.BackendCourse.GroupA1.Api.Template.sln --verify-no-changes
dotnet run --project src/FEDept.BackendCourse.GroupA1.Api.Template
```

The default HTTP development profile listens on `http://localhost:5117`; use `--launch-profile https` to also listen on `https://localhost:7135`. `dotnet dev-certs https --trust` may be needed for local HTTPS. The `.editorconfig` defines formatting and C# style; there is no separate lint project or script.

`dotnet test` needs Docker, and `dotnet run` needs a local `.env` (loaded on startup by DotNetEnv from the current or a parent folder; existing environment variables win) plus `docker compose up -d db mailpit`.

## Architecture

ASP.NET Core Web API for internship exercises with three projects plus tests, following the nkv-backend-service layering: Api → Application + Infrastructure, Infrastructure → Application, Application references no project (only the `Microsoft.Extensions.*.Abstractions`/`Options` packages and BCrypt). Request flow: controller → `I*Service` → `I*Repository` → `AppDbContext`.

`Application` holds the business logic and the contracts Infrastructure implements: `Services/` (`RegistrationService` for sign-up with OTP or magic-link confirmation, `LoginService` for login challenges and refresh, `RbacAuthorizer` for access checks, `RbacAdminService` for the `/admin/rbac` changes, `RbacBootstrapService` for the first catalog, `UserProfileService` for the profile and photo reads with own and foreign access, each behind an interface), `Repositories/` (`IUserRepository`, `IRegistrationChallengeRepository`, `ILoginChallengeRepository`, the RBAC `IRoleRepository`, `IPermissionRepository`, `IGrantRepository`, `IUserRoleRepository` and `IRbacPolicyRepository`, plus `IUnitOfWork`/`ITransaction` for the row-locking transactions and `UniqueConstraintViolationException`), `Models/` (non-entity data classes: result types, token types, `LoginOptions`, `RegistrationOptions`, `RbacOptions`, `RbacPolicySnapshot`, the RBAC `*Details` records, the `EmailAddress` and `RbacName` value objects that own email and RBAC name normalization) and `Models/Entities/` (persistence-ignorant entities and enums; `LoginChallenge`, `RegistrationChallenge` and the RBAC `Role`, `Permission` and `Grant` are aggregates with private setters that change only through their own methods; `PermissionAction` and `GrantAction` are built only by their aggregate), `Authentication/` (`ITokenService`, `IFailedLoginLimiter`), `Email/` (`IEmailSender`, `ILoginEmailSender`, `EmailDeliveryException`), `Audit/` (`AuthAudit`, `RegistrationAudit`, `RbacAudit`, `UserProfileAudit`), `Storage/` (`IPhotoStorage`, the photo read boundary), `Security/` (password and secret hashing, OTP and magic-link token generation), `Users/` (`UserIds`), `Rbac/` (`RbacNames` description rule and limits, `RbacCatalog` built-in names, `RbacPolicyCache` versioned snapshot cache) and `Extensions/`.

`Infrastructure` holds the technology: `Persistence/` (`AppDbContext` split into partial files, one `IEntityTypeConfiguration` class per entity in `Persistence/EntityTypeConfiguration/<Feature>/` (`Rbac/` holds the role, permission, grant and user-role mappings), applied with `ApplyConfigurationsFromAssembly`; PostgreSQL via Npgsql), `Migrations/`, `Repositories/` (EF implementations, including the `FOR UPDATE` queries and the RBAC repositories), `Authentication/` (`JwtTokenService`, `JwtOptions`, `FailedLoginLimiter` on `IMemoryCache`, `TokenSigningException`), `Email/` (`SmtpEmailSender`, `SmtpOptions`) and `Storage/` (`PhotoStorageOptions`, the development-only `LocalPhotoStorage` and the `S3PhotoStorage` on `AWSSDK.S3`). Tests mirror the feature split (`Registration/`, `Auth/`, `Security/`, `Users/` with `UserProfileTestKit` and the Floci S3 `FlociFixture`, `Rbac/` with `RbacTestKit` and a test-only protected controller, `Authorization/` with `AuthorizationTestKit` for outages and test-only receipt and owned-resource controllers). The API project holds controllers, contracts and `Authentication/` (cookie helper, `AccessCookie` authentication handler, CSRF and HTTPS middleware, startup validation of auth settings), `Authorization/` (`[RequirePermission]` and `[AcceptReceipt]` attributes with their handlers, `RouteAccess` as the only reader of access declarations, `RouteDeclarationMiddleware` and the `routes` health check, result handler for the 403/503 bodies, `rbac` health check, `RbacStartupService` for bootstrap and cache warm-up), `RbacAdminController` for the `/admin/rbac` endpoints, `UsersController` for `/users/{userId}` and its photo, and `Users/` (profile mapper, `PUBLIC_API_BASE_URL` options, photo storage validator). Every endpoint needs `[AllowAnonymous]`, exactly one `[RequirePermission]`, or `[AcceptReceipt]` (alone or with one permission); any other declaration answers 503 and makes `/health` unhealthy.

`Program.cs` is the composition root but holds no registrations itself: each project registers its own services through `DependencyInjection.cs` at its root (`AddApplication`, `AddInfrastructure`, `AddApi`), and `Program.cs` calls the three and builds the pipeline. Scope validation and validate-on-build are on in every environment, so a singleton that captures a scoped service fails at startup. Keep lifetimes as they are: `AppDbContext`, repositories, unit of work and the feature services (including the RBAC ones) are scoped; token service, failed-login limiter, SMTP sender, `AuthAudit`, `AuthCookies`, `RbacAudit`, `UserProfileAudit`, `RbacPolicyCache`, `ReceiptAuthorizationHandler`, `RouteDeclarationCheck`, the photo storage and its `IAmazonS3` client (registered so the container disposes it) are stateless or synchronized singletons. Code reads the clock through the injected `TimeProvider`, never `DateTimeOffset.UtcNow`. Auth keys are required at startup (git-ignored `.env` for both `dotnet run` and Compose). Tests run the API in memory through `WebApplicationFactory<Program>` against a Testcontainers PostgreSQL; `RegistrationTestFactory` injects random keys. Development applies migrations on startup when `Database:ApplyMigrations` is true. The OpenAPI contract is maintained by hand in `docs/openapi.yaml`. `docs/questions.md` collects answered questions about the project's design, grouped by topic (Architecture first); add new ones under the matching heading.

## Behavioral guidelines

**Tradeoff:** These guidelines bias toward caution over speed. For trivial tasks, use judgment, and skip the superpowers brainstorming and plan-writing skills.

## 1. Think Before Coding

**Don't assume. Don't hide confusion. Surface tradeoffs.**

Before implementing:
- State your assumptions explicitly. If uncertain, ask.
- If multiple interpretations exist, present them - don't pick silently.
- If a simpler approach exists, say so. Push back when warranted.
- If something is unclear, stop. Name what's confusing. Ask.

## 2. Simplicity First

**Minimum code that solves the problem. Nothing speculative.**

- No features beyond what was asked.
- No abstractions for single-use code.
- No "flexibility" or "configurability" that wasn't requested.
- No error handling for impossible scenarios.
- If you write 200 lines and it could be 50, rewrite it.

Ask yourself: "Would a senior engineer say this is overcomplicated?" If yes, simplify.

## 3. Surgical Changes

**Touch only what you must. Clean up only your own mess.**

When editing existing code:
- Don't "improve" adjacent code, comments, or formatting.
- Don't refactor things that aren't broken.
- Match existing style, even if you'd do it differently.
- If you notice unrelated dead code, mention it - don't delete it.

When your changes create orphans:
- Remove imports/variables/functions that YOUR changes made unused.
- Don't remove pre-existing dead code unless asked.

The test: Every changed line should trace directly to the user's request. API changes include updating `docs/openapi.yaml` and adding EF Core migrations where the schema changes.

## 4. Goal-Driven Execution

**Define success criteria. Loop until verified.**

Transform tasks into verifiable goals:
- "Add validation" → "Write tests for invalid inputs, then make them pass"
- "Fix the bug" → "Write a test that reproduces it, then make it pass"
- "Refactor X" → "Ensure tests pass before and after"

For multi-step tasks, state a brief plan:
```
1. [Step] → verify: [check]
2. [Step] → verify: [check]
3. [Step] → verify: [check]
```

Verify with `dotnet test` (Docker must be running) and `dotnet format --verify-no-changes`. If Docker is unavailable, say so rather than skipping verification silently.

Strong success criteria let you loop independently. Weak criteria ("make it work") require constant clarification.

---

**These guidelines are working if:** fewer unnecessary changes in diffs, fewer rewrites due to overcomplication, and clarifying questions come before implementation rather than after mistakes.
