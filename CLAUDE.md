# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Development commands

Requires .NET 10 SDK (`global.json` pins 10.0.402 with `latestFeature` roll-forward).

```bash
dotnet build BackendCourse.sln
dotnet test BackendCourse.sln
dotnet test tests/BackendCourse.Api.IntegrationTests --filter FullyQualifiedName~GetHealth_ReturnsOk
dotnet format BackendCourse.sln --verify-no-changes
dotnet run --project src/BackendCourse.Api
```

The default HTTP development profile listens on `http://localhost:5117`; use `--launch-profile https` to also listen on `https://localhost:7135`. `dotnet dev-certs https --trust` may be needed for local HTTPS. The `.editorconfig` defines formatting and C# style; there is no separate lint project or script.

`dotnet test` needs Docker, and `dotnet run` needs the local `.env` plus `docker compose up -d db mailpit`. DotNetEnv loads the nearest `.env` from the working directory or its parents before configuration is built, without overwriting existing environment variables.

## Architecture

ASP.NET Core Web API for internship exercises with three production layers and four test projects. All projects keep the `BackendCourse` prefix. `Api` references `Application` and `Infrastructure`; `Infrastructure` references `Application`, never the reverse.

`Application` owns registration/login use cases, entities, options, audit policy, email normalization, and repository/security/email/service interfaces. `Infrastructure` implements PostgreSQL repositories and transactions, EF Core persistence and migrations, SMTP delivery, password/challenge cryptography, JWT, and cached failed-login limits. Controllers depend on application service interfaces, not database contexts. Keep row-lock ordering, transaction boundaries, and conditional activation checks intact when changing authentication persistence.

The `Api` project holds HTTP controllers/contracts and `Authentication/` (cookie helper, `AccessCookie` authentication handler, CSRF and HTTPS middleware, startup validation of auth settings). Tests are split into `Application.Tests`, `Infrastructure.Tests`, `Api.Tests`, and `Api.IntegrationTests`. Preserve PostgreSQL/Testcontainers coverage for concurrent confirmation, throttling, and migration behavior; do not replace it with in-memory EF tests.

`Program.cs` is the composition root. Auth keys are required at startup (git-ignored `.env` for both `dotnet run` and Compose). Tests run the API in memory through `WebApplicationFactory<Program>` against a Testcontainers PostgreSQL; `RegistrationTestFactory` injects random keys. Development applies migrations on startup when `Database:ApplyMigrations` is true. The OpenAPI contract is maintained by hand in `docs/openapi.yaml`.
