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

`dotnet test` needs Docker, and `dotnet run` needs the local `.env` loaded (`set -a; source .env; set +a`) plus `docker compose up -d db mailpit`.

## Architecture

ASP.NET Core Web API for internship exercises with two projects plus tests. `Infrastructure` holds EF Core (`AppDbContext`, PostgreSQL via Npgsql, migrations), `Registration/` (sign-up with OTP or magic-link confirmation), `Authentication/` (`LoginService`, `JwtTokenService`, `login_challenges`, `FailedLoginLimiter`, `AuthAudit`), and the parts both features share: `Security/` (password and secret hashing, OTP and magic-link token generation, `ChallengeMethod`), `Email/` (`IEmailSender`, `ILoginEmailSender`, `SmtpEmailSender`) and `Users/` (`User`, `UserStatus`, `EmailNormalizer`). Tests mirror this layout (`Registration/`, `Auth/`, `Security/`, `Users/`). The API project holds controllers, contracts and `Authentication/` (cookie helper, `AccessCookie` authentication handler, CSRF and HTTPS middleware, startup validation of auth settings).

`Program.cs` is the composition root. Auth keys are required at startup (git-ignored `.env` for both `dotnet run` and Compose). Tests run the API in memory through `WebApplicationFactory<Program>` against a Testcontainers PostgreSQL; `RegistrationTestFactory` injects random keys. Development applies migrations on startup when `Database:ApplyMigrations` is true. The OpenAPI contract is maintained by hand in `docs/openapi.yaml`.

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
