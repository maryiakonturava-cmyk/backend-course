# 2.1.4 User profile read: safe profile and protected photo (spec)

Plan: [../plans/2-1-4-user-profile-read.md](../plans/2-1-4-user-profile-read.md)

Status: approved on 2026-12-21. Branch: `feat/2-1-3-rbac`.

## 1. Overview

**Goal.** An active user reads their own profile with `users@read`, and someone else's profile with `users@read` plus `users@read_any`. Both permission checks finish before the target row is looked up, so a user without `read_any` gets **403** for a real id and for an invented one alike. The answer always has exactly seven fields. The photo is served only through a protected API route that repeats the same checks.

**Why.** This is course assignment 2.1.4. The access chain (2.1.2) and RBAC (2.1.3) already exist on this branch, so this task adds the first real resource that uses them. Profile editing (photo upload, display name) and deletion come in later assignments and build on the columns, the storage interface and the safe profile added here.

**Size.** A project: two new routes, a schema change with a migration, a storage boundary with two backends (local disk and S3), a new compose service, new test infrastructure (a Floci container) and docs.

**In scope**

- `GET /users/{userId}` and `GET /users/{userId}/photo`.
- `display_name` and `photo_key` columns on `users`, a database check on `status`, and a unique index on `photo_key`.
- A photo storage interface with `read`, a local-disk backend for development, and an S3 backend for production.
- A Floci (local S3 emulator) service in `compose.yaml` and a Floci test container.
- `PUBLIC_API_BASE_URL` and the storage settings, validated at startup.
- Per-user rate limits, separate for the profile and the photo: 120 a minute for own reads, 60 for foreign reads.
- The audit events of section 1.5 of the source.
- `docs/openapi.yaml`, `README.md`, `.env.example`, `CLAUDE.md`, `docs/questions.md` (only if a design question comes up) and tests.

**Out of scope**

- Writing `display_name` or a photo (upload, WebP conversion, metadata stripping, atomic key swap). That is profile editing. Its validation rules for `display_name` are listed in section 7.1 only so the database checks match them.
- Deleting users, the `deleting` → `deleted` worker and anonymization, and the storage `delete` operation. Source 1.3.4 lists `read(key)` and `delete(key)` for the interface but says viewing uses only `read`; `delete` is added by the task that first calls it (D-10).
- An admin user list (`users@list`).
- A storage health check (see D-9).

**Must not happen**

- A field outside the seven reaches the response: no `passwordHash`, `photoKey`, roles, versions or internal flags.
- A user without `read_any` can tell whether a foreign id exists.
- A database, RBAC or storage failure looks like **401**, **403** or **404**.
- The response or a log line contains the storage key, a bucket address, a local path or a signed URL.
- A log line contains an email, `displayName`, `photoUrl`, photo bytes, `photo_key`, cookies or tokens.

## 2. Source

The assignment page `courses-content/backend/A/1/ru/2.1.4 Просмотр данных пользователя.md` in `pavel-skripko-innowise/inno-fe-be-a1`, read on 2026-12-21. Sections 1.1 to 1.6 are binding. The theory part explains them and is used where the practical part is silent.

## 3. What exists and what is missing

**Exists**

- `UserStatus` has all five values of source 1.1: `Pending`, `Active`, `Blocked`, `Deleting`, `Deleted`. `Deleting` means an asynchronous deletion was accepted and the user's tokens already stopped working; `Deleted` means cleanup and anonymization are finished. The deletion feature itself comes in a later assignment; this task only has to show such a target correctly (`photoUrl: null`, photo **404**).
- `RbacCatalog.UsersActions` holds all seven `users` actions, and the `user` role gets `users@read`, `users@update` and `users@delete` on activation (2.1.3).
- `AccessCookieAuthenticationHandler` accepts only an existing `active` user and answers **503** `authorization_unavailable` when the status cannot be read (2.1.2).
- `[RequirePermission]` with `PermissionAuthorizationHandler` gives **403** `permission_denied` or **503** `authorization_unavailable` and logs the refusal.
- `IRbacAuthorizer.AuthorizeAsync(userId, permission, action, ct)` returns `Allowed`, `Denied` or `Unavailable`.
- `DependencyFailureHandler` turns database exceptions into **503**.
- CORS already allows credentials for the exact frontend origin, and GET needs no CSRF header.
- The rate limiter runs after authentication, so the signed-in user's `sub` is known when it picks a partition.

**Missing**

- `display_name` and `photo_key` on `User`, the migration and the database checks.
- The two routes, the profile service, the safe-profile mapping and the response contract.
- The `userId` format check.
- The storage interface and both backends, the S3 package, compose and test containers.
- `PUBLIC_API_BASE_URL`, the storage options and their startup validation.
- The rate-limit policies (profile and photo, self and foreign) and the profile audit events.

## 4. Approaches

Where the second permission check (`read_any`) lives:

- **A (chosen): an Application service.** The route declares `[RequirePermission("users", "read")]`. The controller calls `IUserProfileService`, which compares the ids, asks `IRbacAuthorizer` for `users@read_any` when they differ, and only then reads the row. This follows the `RbacAdminService` pattern, keeps "controller → service → repository", and is testable without HTTP.
- **B: a second authorization requirement** ("`read_any` when the target is foreign") enforced by ASP.NET from the route value. The route rule allows only one `[RequirePermission]`, so `RouteAccess` would need a new declaration kind. More moving parts, and it loosens a rule 2.1.2 just made strict.
- **C: the checks in the controller.** Breaks the "controller → service" rule in `CLAUDE.md`. Dropped.

The user did not pick between A and B; A is the author's call and can be changed at review.

S3-compatible server for development and tests:

- **1 (chosen by the user first): the last MinIO image** `minio/minio:RELEASE.2025-09-07T16-13-09Z` with `Testcontainers.Minio`. Dropped on 2026-12-21: `minio/minio` and `minio/mc` no longer exist on Docker Hub, the Quay copy refuses pulls, and the MinIO README says the community edition is now source only (the old binaries at dl.min.io answer 410).
- **2: Chainguard's MinIO image** (`cgr.dev/chainguard/minio`). Starts and works, but the free tier has only the `latest` tag and no Testcontainers module.
- **3 (chosen by the user on 2026-12-21): Floci**, a free MIT-licensed local AWS emulator, pinned to `floci/floci:2.7.0`, with its own .NET module `Floci.Testcontainers.Aws` 1.2.0, which depends on `Testcontainers` 4.17.0, the version this project already uses. Checked by hand: it starts, its health check answers `UP`, and it creates a bucket, stores and reads an object, and answers `NoSuchKey` and `NoSuchBucket` like S3. It is an emulator, not a real S3 server; it runs only on developer machines and in tests, and production points at real S3.
- **4: other S3 servers (SeaweedFS, Garage).** Need their own setup and a new tool.

The application code is the same for all three: it uses the AWS S3 client.

## 5. The chain

For both routes, in this order:

| Step | Where | Failure |
|---|---|---|
| 1. Route declaration | `RouteDeclarationMiddleware` (exists) | **503** `authorization_unavailable` |
| 2. Access token and current status | `AccessCookieAuthenticationHandler` (exists) | **401** `invalid_session`, or **503** |
| 3. Rate limit | `UseRateLimiter` with the new `users-profile` or `users-photo` policy | **429** `too_many_requests` |
| 4. `users@read` | `[RequirePermission("users", "read")]` (exists) | **403** `permission_denied`, or **503** |
| 5. `userId` format | route validation on the action parameter, answered by `[ApiController]` | **400** validation problem |
| 6. Self or foreign | `UserProfileService`: ordinal compare of `userId` with the actor's id | none |
| 7. `users@read_any` if foreign | `UserProfileService` through `IRbacAuthorizer` | **403** `permission_denied`, or **503** `authorization_unavailable` |
| 8. Target lookup | repository, only the needed columns | **404** `not_found`, or **503** on a database error |
| 9. Photo only: storage read | `IPhotoStorage.ReadAsync`, only when the row has a key and the status is not `deleting`/`deleted` (otherwise **404** at step 8) | **503** `service_unavailable` when storage is unavailable or the object is missing |

Step 5 runs after authentication, by the user's choice (D-2): the format is ordinary model validation, so ASP.NET checks it after the authorization middleware. A guest with a malformed id gets **401**, and a user without `users@read` gets **403**, before the format is looked at. The source lists the format first (1.3.1 step 1); this order differs on purpose. The format is still checked before `read_any` and before any lookup.

Step 3 sits where the pipeline already has the rate limiter, between authentication and authorization. A user without `users@read`, and a request with a malformed id, therefore use up permits; that is accepted.

**Self or foreign.** The actor's id is the `sub` claim, which `JwtTokenService` writes as a lowercase `D`-format Guid. The route value is compared with it by `string.Equals(..., StringComparison.Ordinal)`, without any conversion, as 1.3.1 requires. So the user's own id written in uppercase counts as foreign and needs `read_any`.

**Lookup key.** After the rights checks the route value is parsed with `Guid.TryParseExact(value, "D")`. A value that passes the format rule but is not a `D`-format Guid (`abc_1`, a 32-digit `N` form) cannot match a row and answers **404**.

## 6. Contracts

### 6.1 Routes

`UsersController`, `[ApiController]`, `[Route("users")]`. Both actions carry `[RequirePermission(RbacCatalog.UsersPermission, "read")]` and `[EnableRateLimiting("users-profile")]` on the profile or `[EnableRateLimiting("users-photo")]` on the photo.

**`GET /users/{userId}`**

- **200** `UserProfileResponse`.
- **400** `ValidationProblemDetails` with `errors.userId`, like the other 400 answers.
- **401** `invalid_session`, **403** `permission_denied`, **404** `not_found`, **429** `too_many_requests` with `Retry-After`, **503** `authorization_unavailable` (session or RBAC) or `service_unavailable` (database).

**`GET /users/{userId}/photo`**

- **200** the object bytes, streamed, with `Content-Type: image/webp`, `X-Content-Type-Options: nosniff`, `Cache-Control: private, max-age=300`, `Vary: Cookie` (so the browser does not serve the cached photo to the next user signed in on it). No `Content-Disposition`, no file name, no storage headers (`ETag`, `x-amz-*`) copied through.
- **404** `not_found` when the user is missing, has no `photo_key`, or is `deleting`/`deleted`. Storage is not called in those cases.
- **503** `service_unavailable` when storage is unavailable, and when the row has a key but the object is missing (inconsistency). The rest as for the profile.

### 6.2 `userId` format

`^[A-Za-z0-9_-]{1,128}$`, checked against the raw route value with a `[RegularExpression]` (and a length limit) on the `string userId` action parameter. `[ApiController]` turns a failure into the standard **400** `ValidationProblemDetails` with `errors.userId`, like the other 400 answers. No middleware and no route constraint: a route constraint would answer **404** instead of **400**.

### 6.3 Safe profile

```csharp
public sealed record UserProfileResponse(
    string Id, string Email, string? DisplayName, string? PhotoUrl,
    string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
```

- `Id`: the Guid in `D` format.
- `Email`: stored value, already normalized; not masked.
- `DisplayName`: stored value or `null`; not corrected on read.
- `PhotoUrl`: `null` when `photo_key` is null or the status is `Deleting` or `Deleted`; otherwise `{PUBLIC_API_BASE_URL}/users/{id}/photo`. The key is never part of it.
- `Status`: lowercase: `pending`, `active`, `blocked`, `deleting`, `deleted`.
- `CreatedAt`, `UpdatedAt`: converted to UTC (`+00:00`) before serialization, which gives RFC 3339.

The response is built by one explicit mapping from a seven-column row record, never by serializing `User`. The same shape serves own, foreign and future admin reads. A target in any of the five statuses is visible to a caller with the needed rights.

### 6.4 Application project

- `Services/IUserProfileService`, `Services/UserProfileService` (scoped):
  - `Task<ProfileReadResult> GetProfileAsync(Guid actorUserId, string targetUserId, CancellationToken ct)`
  - `Task<PhotoReadResult> GetPhotoAsync(Guid actorUserId, string targetUserId, CancellationToken ct)`
- `Models/`: `UserProfileRow(Guid Id, string Email, string? DisplayName, string? PhotoKey, UserStatus Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)`, `UserPhotoRow(Guid Id, UserStatus Status, string? PhotoKey)`, and the result types. Each result says self or foreign, so the controller can pick the audit fields:
  - profile: found (row), denied, not found, RBAC unavailable;
  - photo: found (stream), denied, not found, RBAC unavailable, storage unavailable, object missing.
- `Repositories/IUserRepository`: `FindProfileAsync(Guid id, ct)` → `UserProfileRow?` and `FindPhotoAsync(Guid id, ct)` → `UserPhotoRow?`. Both project in SQL (`Select` into the record, `AsNoTracking`), so only those columns are read (1.6).
- `Storage/IPhotoStorage`:
  - `Task<PhotoObjectRead> ReadAsync(string key, CancellationToken ct)`: found (an open `Stream`, the caller disposes it), not found, unavailable.
- `Models/Entities/User`: add `string? DisplayName` and `string? PhotoKey`.
- `Audit/UserProfileAudit` (singleton), see section 8.

### 6.5 Infrastructure project

- `Storage/LocalPhotoStorage`: a root folder from settings; the key is the file name. Keys containing anything outside `[A-Za-z0-9_.-]`, or equal to `.`/`..`, are treated as not found, so a key can never leave the root. I/O errors other than "file not found" give unavailable.
- `Storage/S3PhotoStorage`: `IAmazonS3` from the `AWSSDK.S3` package.
  - Read: `GetObjectAsync`. `NoSuchKey` gives not found. `NoSuchBucket` (also a 404) gives unavailable, because a missing bucket is a configuration fault, not a missing photo. Other `AmazonServiceException`, `HttpRequestException` and timeouts give unavailable. The response stream is returned as is, so the object is streamed, never buffered (1.6).
  - Rights: the production credentials need `s3:GetObject` and `s3:ListBucket` on the bucket. Without `s3:ListBucket`, AWS answers a missing key with **403** instead of 404, so a missing object would look like an outage (**503**). Floci does not check rights by default and always answers 404, so tests cannot catch this; it goes in the README.
  - Client settings: `Timeout` 5 seconds and `MaxErrorRetry` 2 by default (options `S3:TimeoutSeconds`, `S3:MaxErrorRetry`), so an outage turns into **503** within seconds instead of minutes.
- `Storage/PhotoStorageOptions`, section `PhotoStorage`:
  - `Backend`: `S3` (default) or `Local`.
  - `LocalRoot`: folder for `Local`.
  - `S3:ServiceUrl` (empty means AWS), `S3:Region`, `S3:Bucket`, `S3:AccessKey`, `S3:SecretKey`, `S3:ForcePathStyle` (true for Floci).
- Validation with `ValidateOnStart`: `Local` is allowed only in the `Development` environment (the source allows local disk only for one development instance); `S3` needs a bucket and keys. The backend is registered as a singleton (`IAmazonS3` is thread-safe).
- `UserConfiguration`: the two new properties, the checks and the index (section 7).

### 6.6 API project

- `Controllers/UsersController`.
- `Users/UserProfileMapper`: `UserProfileRow` + base URL → `UserProfileResponse`.
- `Users/PublicApiOptions`: bound from the top-level key `PUBLIC_API_BASE_URL`, the exact name in 1.1. Validated at start: an absolute `https` URI with no query or fragment; a trailing `/` is trimmed. HTTPS is required in every environment, including tests (`https://api.example.test`).
- `DependencyInjection.AddApi`: the `users-profile` and `users-photo` rate-limit policies and the options.

### 6.7 Rate limit

Two policies, `users-profile` and `users-photo`, built by one shared partition function, so the profile and the photo each have their own budget. The user chose this reading of 1.6 ("own profile and photo: 120 a minute", read as 120 for each route): opening a profile page with its photo costs one permit from each budget.

- Signed-in caller: partition `{policy}:self:{sub}` with `UserProfileOptions.SelfReadPermitPerMinute` (default 120), or `{policy}:foreign:{sub}` with `ForeignReadPermitPerMinute` (default 60). Self or foreign uses the same ordinal compare as section 5.
- No valid session: no limit (one shared no-limit partition). The request always ends with **401** and never uses up a user's budget; authentication has already rejected it, so a limit adds nothing (changed after the final review on 2026-12-21: an IP limit answered 429 instead of 401).
- Fixed one-minute window, no queue, the existing `OnRejected` writes **429** with `Retry-After`. `OnRejected` also writes the audit event for both policies, with `Operation` `profile` or `photo`.
- The test factory raises both limits to 10000, like the other policies. A dedicated test lowers them.

## 7. Schema

One migration on `users`:

| Column | Type | Rule |
|---|---|---|
| `DisplayName` | `varchar(80)`, null | check: `char_length` between 1 and 80, no character in U+0000–U+001F or U+007F–U+009F |
| `PhotoKey` | `varchar(256)`, null | unique index (PostgreSQL allows many NULLs) |
| `Status` | existing text column | new check: one of `Pending`, `Active`, `Blocked`, `Deleting`, `Deleted` (the stored enum names) |

Column names follow the existing `users` mapping (EF default names); the source allows internal names to differ. `photoUrl` is not stored (BCNF: it is derived from the key and configuration).

### 7.1 Display-name rule (for the later edit task)

On write: `null` clears the name; a string is trimmed of Unicode white space at both ends, normalized to NFC, and must then have 1 to 80 code points and no character from U+0000–U+001F or U+007F–U+009F. Internal spaces, case, diacritics and mixed scripts are kept. Nothing in this task writes it; the database checks above are the part that applies now.

## 8. Audit

`UserProfileAudit`, one method, one log template, in the style of `RbacAudit` (key=value pairs; `RequestId` comes from the logging scope):

`UserProfile audit EventName=ProfileRead Operation={profile|photo} Scope={self|foreign} ActorUserId TargetUserId Result Category DurationMs`

| Case | Logged by | Result / Category | `TargetUserId` |
|---|---|---|---|
| foreign read succeeded (profile or photo) | controller | `success` | yes |
| own read succeeded | not logged (1.5 asks only for foreign) | | |
| `users@read` refused | existing `PermissionAuthorizationHandler` (`AccessRejected`, operation and permission) | `denied` | no |
| `users@read_any` refused | controller | `denied` / `read_any` | no |
| **404** after an allowed lookup | controller | `not_found` | yes |
| rate limit | `OnRejected` | `rate_limited` | no |
| RBAC unavailable for `read_any` | controller | `unavailable` / `rbac` | no |
| database unavailable | existing `DependencyFailureHandler` | as today | no |
| storage unavailable | controller | `unavailable` / `storage` | yes |
| key without object | controller, at **Error** level so monitoring sees it | `inconsistent` / `photo_object_missing` | yes |

`DurationMs` is measured from the start of the action with `TimeProvider.GetTimestamp()` / `GetElapsedTime()`. Never logged: email, `displayName`, `photoUrl`, photo bytes, `photo_key`, passwords, hashes, challenges, JWTs, `Cookie`, `Set-Cookie`, roles, the profile, the response body, whole request headers.

## 9. Decisions made while writing

- **D-1** `read_any` is checked in the service, not as a second declaration (approach A).
- **D-2** The format check is model validation on the action parameter, so it runs after authentication and `users@read` (the user's choice), and before `read_any` and the lookup.
- **D-3** Self or foreign is an ordinal string compare; the uppercase own id is foreign.
- **D-4** A well-formed id that is not a `D`-format Guid is **404** after the rights checks.
- **D-5** Profile and photo have separate rate-limit budgets per scope (the user's choice; the source wording allows a shared or a separate reading).
- **D-6** Development uses `Local` by default (`appsettings.Development.json`, folder `.data/photos`, git-ignored), so `dotnet run` needs no S3 server. The compose `api` service uses `S3` against the `floci` service. Both backends are exercised.
- **D-7** `created_at` stays assigned by the application through `TimeProvider`, as the project rules require, not by a database default. The column still never changes after insert.
- **D-8** The storage key for local disk is a plain file name; there are no subfolders.
- **D-9** No storage health check. A storage outage shows up as **503** on the photo route and in the audit; making `/health` depend on storage would mark the whole API unhealthy when only photos are affected.
- **D-10** The storage interface has only `ReadAsync`. Nothing in this task deletes, so `delete` waits for profile editing or user deletion, whichever calls it first.

## 10. Compose and tests infrastructure

**Compose.**

- `floci`: `floci/floci:2.7.0`, port `127.0.0.1:4566`, a named volume on `/app/data`, and a health check on `/_floci/health`. Floci accepts any keys by default; compose uses the development keys `test`/`test`.
- `floci-init`: a one-shot container, pinned to a fixed tag, that creates the `profile-photos` bucket (`PUT http://floci:4566/profile-photos`; Floci accepts unsigned requests by default) and exits. The builder picks the image and checks that the tag exists.
- `api`: `PhotoStorage__Backend=S3`, `PhotoStorage__S3__ServiceUrl=http://floci:4566`, `PhotoStorage__S3__ForcePathStyle=true`, bucket and keys, `PUBLIC_API_BASE_URL`; it waits for `floci-init` to finish.
- `.env.example` and the README get the new settings and `docker compose up -d db mailpit floci floci-init`.

**Tests.**

- `RegistrationTestFactory` (used by 30 test classes, each with its own PostgreSQL) gets `PhotoStorage:Backend=Local` with a fresh temp folder, `PUBLIC_API_BASE_URL=https://api.example.test` and both limits at 10000. It does not start Floci, so the test run does not double its containers.
- `S3PhotoStorageTests` starts its own Floci container (`Floci.Testcontainers.Aws` 1.2.0, the pinned image) and tests the S3 backend directly: read found, read not found, missing bucket gives unavailable, unavailable (a stopped container or a wrong port).
- `S3PhotoTestFactory`, a variant of the test factory with Floci and `Backend=S3`, runs one full `GET /users/{id}/photo` through the S3 backend. `RegistrationTestFactory` is `sealed`, so the builder either unseals it with an overridable settings hook or shares the settings in a helper; copying the whole settings list is not acceptable.
- `BrowserProtectionTests` starts the host with `UseEnvironment("Production")`. With `Backend=Local` from the shared factory, the "Local only in Development" check would stop it from starting, so that test sets `Backend=S3` with placeholder bucket and keys (nothing calls storage there).
- The first plan step confirms that the pinned Floci image still pulls and that `Floci.Testcontainers.Aws` 1.2.0 builds with the project.

## 11. Tests

- Own profile with `users@read`: **200**, exactly the seven fields (JSON property names compared as a set), lowercase status, UTC timestamps, `photoUrl` null or the API URL.
- Foreign profile with `read` and `read_any`: **200**, same field set.
- No `users@read`: **403** for own id, foreign id and invented id.
- `read` without `read_any`: **403** for an existing foreign id and an invented id; the two answers are byte-identical.
- Both rights, invented id: **404**. Well-formed non-Guid id: **404**. Uppercase own id without `read_any`: **403**.
- Malformed id (`a b`, 129 characters, `ü`) with `users@read`: **400**. The same id from a guest: **401**; from a user without `users@read`: **403**.
- Each of the five target statuses is visible; `deleting` and `deleted` give `photoUrl: null` and photo **404** without calling storage (a storage fake that fails the test when called).
- A caller in `pending`, `blocked`, `deleting`, `deleted` or missing: **401** `invalid_session` (existing handler, one parametrized test on the new route).
- Photo: found (bytes and the three headers, no `Content-Disposition`), no key **404**, key without object **503** and the Error event, storage unavailable **503**.
- RBAC unavailable during `read_any`: **503** `authorization_unavailable`. Database unavailable during lookup: **503**.
- Rate limit: the 121st own read and the 61st foreign read in a minute get **429**, for the profile and for the photo; using up the profile budget leaves the photo budget untouched, and the other way round.
- Audit: the events of section 8 with the right fields, and none of the forbidden values in any captured log line for a full run of the scenarios.
- The response never contains `passwordHash`, `photoKey` or the key value (checked on the raw body).
- Migration: the new checks reject an 81-character name, a name with U+0007 and an unknown status; the unique index rejects a second user with the same key.
- Options: `Local` outside Development fails at start; a non-HTTPS `PUBLIC_API_BASE_URL` fails at start.
- The route declaration check stays healthy with the new controller.

## 12. Acceptance criteria

- All of section 11 passes with `dotnet test` (Docker running); line coverage stays at or above 80%.
- `dotnet format --verify-no-changes` is clean apart from the known local ENDOFLINE noise.
- `dotnet ef migrations has-pending-model-changes` reports no changes after the migration.
- `docs/openapi.yaml` describes both routes, the `UserProfile` schema, the cookie security scheme and every answer code; the linter shows no new warnings.
- `docker compose up` starts the API with S3 storage against Floci; a manually seeded photo is served through the API.
- `CLAUDE.md` Architecture names the new `Storage/` folders, `Users/` in the API project, `UsersController` and `UserProfileService`.

## 13. Risks

- **Floci is a young emulator.** Its .NET module is at 1.x, and rare S3 behaviour may differ from AWS. Accepted because it only runs locally and in tests and the route only reads objects, which was checked by hand; production uses real S3. If it breaks, the fallback is Chainguard MinIO (option 2) with a generic container.
- **Floci runs many AWS services in one image**, so the container is heavier than a plain S3 server. Accepted for a development and test tool.
- **The photo route has no real data yet.** Until profile editing exists, photos come only from tests or manual seeding.
- **Rate-limit permits before 403.** A user without `users@read` uses up their budget; harmless, since they can do nothing with the route anyway.
