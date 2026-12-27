# .NET Core Web API Template for Front End Department / Back End Course

Starter ASP.NET Core Web API for full-stack internship exercises. It includes account registration and email confirmation, plus sign-in with optional email challenges and cookie-based sessions. Exercises can add domain features progressively.

## Repository layout

```text
src/FEDept.BackendCourse.GroupA1.Api.Template/             API project
src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure/  Infrastructure and persistence
tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/    Integration tests
```

## Prerequisites

- .NET 10 SDK

The repository pins its SDK feature band in [`global.json`](global.json). Install SDK `10.0.402` or a later `10.0.x` feature band.

Verify the installed SDK:

```bash
dotnet --version
```

## Run locally

Create the local `.env` file described in [Authentication keys](#authentication-keys). Start PostgreSQL and Mailpit, then run the API:

```bash
docker compose up -d db mailpit
dotnet run --project src/FEDept.BackendCourse.GroupA1.Api.Template
```

On startup the API loads `.env` with [DotNetEnv](https://github.com/tonerdo/dotnet-env), searching the current folder and then each parent, so it also works when an IDE starts the API from the project folder. Variables already set in the environment take precedence over `.env`. If `.env` is missing or incomplete, startup fails with:

```text
Microsoft.Extensions.Options.OptionsValidationException: Jwt:AccessSecret must be at least 32 bytes.; ...
```

The host-run API connects to this project's PostgreSQL at `localhost:5433` and applies pending migrations in Development. Port `5432` remains available for other local PostgreSQL instances. Mailpit is at `http://localhost:8025`.

By default, the development profiles expose the API at:

- HTTP: `http://localhost:5117`
- HTTPS: `https://localhost:7135`

To run a specific profile:

```bash
dotnet run --project src/FEDept.BackendCourse.GroupA1.Api.Template --launch-profile https
```

If the HTTPS development certificate is not trusted, run:

```bash
dotnet dev-certs https --trust
```

## Run with Docker Desktop

Create the local `.env` file described in [Authentication keys](#authentication-keys), then start the API, PostgreSQL, Mailpit and Floci (the local S3 emulator for profile photos) containers:

```bash
docker compose up --build -d
```

The API is available at `http://localhost:5117`; OpenAPI is at `http://localhost:5117/openapi/v1.json`. Compose applies pending EF Core migrations before the API starts. PostgreSQL data persists in a named volume.

Mailpit captures registration and sign-in emails locally. View them at `http://localhost:8025`; SMTP listens on `localhost:1025`. The Compose API uses `mailpit:1025`; an API running outside Docker uses `localhost:1025`.

If another service already uses port `5117`, choose another host port:

```bash
API_PORT=5118 docker compose up --build -d
```

With this override, use `http://localhost:5118` and `http://localhost:5118/openapi/v1.json`.

Rebuild and start only the API. Compose starts PostgreSQL if it is stopped:

```bash
docker compose up --build -d api
```

If port `5117` is busy, use `API_PORT=5118 docker compose up --build -d api`.

Start only PostgreSQL:

```bash
docker compose up -d db
```

View API logs:

```bash
docker compose logs -f api
```

Stop containers:

```bash
docker compose down
```

`docker compose down` keeps the database volume. `docker compose down -v` removes the volume and its data.

## Authentication keys

The API refuses to start without four keys of at least 32 bytes, all different. They are read from environment variables in a local `.env` file next to `compose.yaml` (it is git-ignored). Docker Compose loads it into the `api` container; `dotnet run` loads it on startup.

| Environment variable | Meaning |
| --- | --- |
| `Jwt__AccessSecret` | HS256 key for access tokens. |
| `Jwt__RefreshSecret` | HS256 key for refresh tokens. |
| `Login__ChallengeHmacKey` | HMAC key for sign-in OTP and magic-link secrets. |
| `Login__AuditHmacKey` | HMAC key for pseudonymous identifiers in audit logs. |

Create `.env` from the committed [`.env.example`](.env.example), then fill in the four keys:

```bash
cp .env.example .env
```

Generate each key with `openssl rand -base64 32`. Leave `RBAC_BOOTSTRAP_ADMIN_USER_ID` empty for now: it takes a user id (GUID), not a key, and any other value stops the API at startup (see [First RBAC admin](#first-rbac-admin)).

Other sign-in settings:

| Key | Default | Meaning |
| --- | --- | --- |
| `Login:ConfirmationEnabled` | `false` | Require an emailed OTP or link after the password. |
| `Login:ConfirmationMethod` | `Otp` | `Otp` or `MagicLink`; applies to new attempts only. |
| `Login:MagicLinkBaseUrl` | — | Absolute HTTPS URL without a fragment; HTTP is allowed only in Development. Validated whenever `Login:ConfirmationMethod=MagicLink`. Frontend page reads `#token=` and posts it to `/auth/login/confirm`. |
| `Login:LoginPermitPerMinute` | `30` | Login requests allowed per IP per minute. |
| `Login:RefreshPermitPerMinute` | `30` | Refresh requests allowed per IP per minute. |
| `Jwt:Issuer`, `Jwt:Audience` | `groupa1-api`, `groupa1-web` | Must match on issue and verification. |
| `Frontend:Origin` | — | Exact trusted frontend origin for CORS with credentials. |
| `Frontend:CrossSite` | `false` | `true` switches the cookies to `SameSite=None`. |

Registration rate limits. Each endpoint has its own counter per client IP; users behind one shared network (office, university) share that IP, so raise a value if many of them register at once:

| Key | Default | Meaning |
| --- | --- | --- |
| `Registration:RegisterPermitPerMinute` | `5` | `POST /auth/register` requests allowed per IP per minute. |
| `Registration:ResendPermitPerMinute` | `5` | `POST /auth/register/resend` requests allowed per IP per minute. |
| `Registration:ConfirmPermitPerMinute` | `5` | `POST /auth/register/confirm` requests allowed per IP per minute. |

Registration confirmation, checked at startup when `Registration:ConfirmationEnabled=true`:

| Key | Meaning |
| --- | --- |
| `Registration:HmacKey` | HMAC key for registration OTP and magic-link secrets. At least 32 bytes and different from the four authentication keys. |
| `Registration:MagicLinkBaseUrl` | Absolute HTTPS URL without a fragment; HTTP is allowed only in Development. Validated when `Registration:ConfirmationMethod=MagicLink`. |

Cross-origin browser POSTs must send `X-CSRF-Protection: 1` and use `credentials: "include"`.
Forwarded headers trust loopback proxies only. Behind a reverse proxy on another address (one that terminates TLS and forwards plain HTTP), list its networks in `ForwardedHeaders:KnownNetworks` as CIDR ranges, for example `ForwardedHeaders__KnownNetworks__0=10.0.0.0/8` in `.env`. Without it every client shares the proxy IP in the rate limits and failed-login lockout, and `/auth` rejects every request as plain HTTP. An invalid range stops the API at startup. Do not list networks that untrusted clients can reach.

## Profile photos

`GET /users/{userId}/photo` streams the photo whose key is stored in `Users.PhotoKey`. The API reads it from one of two backends, chosen by `PhotoStorage:Backend`:

- `Local` (Development only; any other environment fails at startup): files in `PhotoStorage:LocalRoot`. `appsettings.Development.json` uses `.data/photos`, which is git-ignored, so `dotnet run` needs no S3 server. Put a file there and set its name as a user's `PhotoKey`.
- `S3` (the default): `PhotoStorage:S3:Bucket`, `AccessKey` and `SecretKey` are required, `Region` defaults to `us-east-1`, and `ServiceUrl` (with `ForcePathStyle=true`) points at an S3-compatible server instead of AWS. See `.env.example`.

Compose runs [Floci](https://floci.io/floci/) as the S3 server and `floci-init` creates the `profile-photos` bucket. To use it from `dotnet run`, start it with `docker compose up -d db mailpit floci floci-init` and set `PhotoStorage__Backend=S3`, `PhotoStorage__S3__ServiceUrl=http://localhost:4566`, `PhotoStorage__S3__ForcePathStyle=true`, `PhotoStorage__S3__Bucket=profile-photos` and any non-empty keys. Upload a photo with `curl -X PUT --data-binary @photo.webp http://127.0.0.1:4566/profile-photos/<key>`.

In production the S3 credentials need only `s3:GetObject` on the bucket's objects and `s3:ListBucket` on the bucket; without `ListBucket` a missing object answers `AccessDenied` instead of `NoSuchKey`, and the API reports it as a storage outage rather than a missing photo.

`PUBLIC_API_BASE_URL` (an absolute https URL without a query or fragment) builds the `photoUrl` in profile responses; startup fails without it.

## First RBAC admin

Every endpoint except `/health`, the OpenAPI document and `/auth/*` needs a permission, and `/admin/rbac/*` needs `rbac` `manage`, which only the `admin` role has. On an empty database the API creates the roles and permissions once, at startup, and only when `RBAC_BOOTSTRAP_ADMIN_USER_ID` names an existing user. Until then it logs `BootstrapSkipped` and writes nothing, so nobody can reach `/admin/rbac`; while the variable is set and bootstrap has not run (an unknown user, or an error at startup), `/health` reports `Unhealthy` until a restart bootstraps.

1. Start the API with the variable empty, register an account and confirm it.
2. Find its id: `docker compose exec db psql -U postgres -d groupa1 -c 'SELECT "Id", "Email" FROM "Users";'` lists every user (the `sub` claim of its access token holds the same id).
3. Put the id in `.env` as `RBAC_BOOTSTRAP_ADMIN_USER_ID` and restart the API (`docker compose up -d api` recreates the container with the new value).

That user gets `admin`, and every active user gets `user`. Later starts skip bootstrap, so the variable can stay set or be removed; from then on, manage roles through `/admin/rbac`.

## Endpoints

| Method | Route | Purpose |
| --- | --- | --- |
| `GET` | `/health` | Returns `200 Healthy` when PostgreSQL is reachable, the RBAC policy loads (and, with `RBAC_BOOTSTRAP_ADMIN_USER_ID` set, bootstrap has run) and every route has a valid access declaration, `503 Unhealthy` otherwise. |
| `POST` | `/auth/register` | Register an account; may send an email confirmation. |
| `POST` | `/auth/register/confirm` | Confirm registration with an OTP or magic-link token. |
| `POST` | `/auth/register/resend` | Send a new registration code or link. |
| `POST` | `/auth/login` | Sign in; sets cookies or starts an email challenge. |
| `POST` | `/auth/login/confirm` | Confirm sign-in with an OTP or a magic-link token. |
| `POST` | `/auth/login/resend` | Send a new code or link for an attempt. |
| `POST` | `/auth/refresh` | New token pair from the refresh cookie. |
| `POST` | `/auth/logout` | Clear both session cookies. |
| `GET`, `POST`, `PUT`, `DELETE` | `/admin/rbac/*` | Manage roles, permissions, grants and user roles; needs `rbac` `manage`. |
| `GET` | `/users/{userId}` | Read a safe profile; needs `users` `read`, and `users` `read_any` for another user's id. |
| `GET` | `/users/{userId}/photo` | Stream the profile photo (`image/webp`) with the same rights; see [Profile photos](#profile-photos). |

Example requests are available in [`FEDept.BackendCourse.GroupA1.Api.Template.http`](src/FEDept.BackendCourse.GroupA1.Api.Template/FEDept.BackendCourse.GroupA1.Api.Template.http).

## OpenAPI

OpenAPI is enabled in the Development environment. After starting the API, the document is available at:

```text
http://localhost:5117/openapi/v1.json
```

The template currently exposes the OpenAPI document only; it does not include a Swagger or Scalar user interface.

## Frontend integration

Set `Frontend:Origin` to the frontend's exact origin (for example `http://localhost:3000`). CORS allows that origin with credentials and the `Content-Type` and `X-CSRF-Protection` headers. Cross-origin POSTs must send `X-CSRF-Protection: 1` and use `credentials: "include"`; other origins or missing headers are rejected with `403 csrf_rejected`.

## Build

```bash
dotnet build FEDept.BackendCourse.GroupA1.Api.Template.sln
```

## Test

```bash
dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln
```

Tests start PostgreSQL in Docker through Testcontainers, so Docker must be running.

## Repository conventions

- `.editorconfig` defines shared whitespace and C# style settings.
- `.gitignore` excludes build products, IDE-specific files, test output, and local-only configuration.
- Do not commit secrets. Use environment variables in the local `.env` file for development credentials; `appsettings.Local.json` is ignored for non-secret local overrides.
