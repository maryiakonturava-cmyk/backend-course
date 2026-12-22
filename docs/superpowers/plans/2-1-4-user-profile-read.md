# 2.1.4 User Profile Read Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `GET /users/{userId}` returns the seven-field safe profile and `GET /users/{userId}/photo` streams the stored WebP. Both routes check `users@read`, then `users@read_any` for a foreign id, before any lookup.

**Architecture:** The routes declare `users@read` through the existing `[RequirePermission]`. `UserProfileService` (Application) makes the self/foreign decision, asks `IRbacAuthorizer` for `read_any`, and reads only the needed columns through `IUserRepository`. Photos sit behind `IPhotoStorage`, with a local-disk backend for Development and an S3 backend (AWS SDK) for everything else. Floci, a local AWS emulator, stands in for S3 in compose and in a few tests.

**Tech Stack:** .NET 10, ASP.NET Core, EF Core + Npgsql, `AWSSDK.S3` (new), xUnit, `WebApplicationFactory`, Testcontainers PostgreSQL, `Floci.Testcontainers.Aws` 1.2.0 (new).

**Spec:** [../specs/2-1-4-user-profile-read.md](../specs/2-1-4-user-profile-read.md). "§" below points to it.

## Global Constraints

- Work on branch `feat/2-1-3-rbac`.
- `dotnet test` needs Docker running. If `docker version` shows no server, stop and say so. Do not skip verification.
- The response has exactly `id`, `email`, `displayName`, `photoUrl`, `status`, `createdAt`, `updatedAt`. It is built by an explicit mapping, never by serializing `User`.
- Codes: `invalid_session` 401; `permission_denied` 403; `not_found` 404; `too_many_requests` 429; `authorization_unavailable` 503 for session or RBAC; `service_unavailable` 503 for database or storage. Error bodies are `ErrorResponse` (`code`, `message`). A malformed `userId` gets the standard `ValidationProblemDetails` 400.
- Order of checks: 401 → 429 → 403 `users@read` → 400 format → 403 `users@read_any` → lookup (§5). No lookup and no storage call before both rights pass.
- Never log or return: email, `displayName`, `photoUrl`, photo bytes, `photo_key`, bucket, path, signed URL, password, hash, challenge, JWT, `Cookie`, `Set-Cookie`, roles.
- S3 emulator image: `floci/floci:2.7.0`. `PUBLIC_API_BASE_URL` must be an absolute `https` URI in every environment.
- Application gets no EF Core, ASP.NET Core or AWS types. Register services in the owning `DependencyInjection.cs`, never in `Program.cs`. A singleton never takes a scoped service. The clock is read only through `TimeProvider`.
- The existing tests are the safety net. Change one only where a task names it.
- Every commit message ends with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Stage only the files of the task: `.claude/skills/` and the untracked spec and plan documents are not part of this work.

Short names used below:

- `API` = `src/FEDept.BackendCourse.GroupA1.Api.Template`
- `APP` = `src/FEDept.BackendCourse.GroupA1.Api.Template.Application`
- `INFRA` = `src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure`
- `TESTS` = `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests`
- `test <Filter>` = `dotnet test TESTS --filter FullyQualifiedName~<Filter>`
- `test all` = `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln`

## Review Focus

Inputs the spec implies but does not list. Each has a test in the task named.

1. A profile with no name and no photo must still carry all seven properties, with `displayName` and `photoUrl` as JSON `null`, not left out (Task 4).
2. A percent-encoded id such as `/users/a%2Fb` or `/users/%2e%2e` must get **400**, never reach the lookup, and never match another route (Task 4).
3. A stored key that tries to leave the local root (`../x.webp`, `a/b.webp`) must read as not found and never touch a file outside the root (Task 2).
4. `PUBLIC_API_BASE_URL` with a trailing `/` must not give a double slash in `photoUrl` (Task 4).
5. Guest requests (no or bad cookie) must not use up a signed-in user's rate-limit budget (Task 6).

---

### Task 1: Profile columns and database checks

**Files:**
- Modify: `APP/Models/Entities/User.cs`, `INFRA/Persistence/EntityTypeConfiguration/Users/UserConfiguration.cs`
- Create: `INFRA/Migrations/<timestamp>_UserProfile.cs` (+ `.Designer.cs`, snapshot update), `TESTS/Users/UserSchemaTests.cs`

**Interfaces:**
- Produces: `User.DisplayName : string?`, `User.PhotoKey : string?`; columns `"Users"."DisplayName"` `varchar(80)` and `"Users"."PhotoKey"` `varchar(256)`, both nullable.

- [ ] **Step 1: Check the baseline**

Run: `docker version`, then `test all`.
Expected: Docker reports a server and every test passes. If a test already fails, stop and report it.

- [ ] **Step 2: Check the Floci pieces (§10, §13)**

Run: `docker pull floci/floci:2.7.0` and `docker image inspect floci/floci:2.7.0 --format '{{json .Config.Healthcheck}}'`. Pick a pinned image for `floci-init` (for example `curlimages/curl:<fixed tag>`) and pull it. Then `dotnet add TESTS package Floci.Testcontainers.Aws --version 1.2.0` and `dotnet build TESTS`.
Expected: both images pull, and the build succeeds with `Testcontainers` 4.17.0 resolved. Write the `floci-init` image tag and whether the Floci image has its own health check into the ledger, because Task 7 uses them. If an image does not pull or the build fails, stop and report: §13 names the fallbacks, and the user picks.

- [ ] **Step 3: Write the failing tests** in `UserSchemaTests.cs` (`IClassFixture<RegistrationTestFactory>`)

Each test writes through `AppDbContext` from `factory.Services` and asserts `await Assert.ThrowsAnyAsync<DbUpdateException>(...)` (or `PostgresException` for raw SQL):

```csharp
[Fact] public async Task DisplayName_81Characters_IsRejected()        // new string('a', 81)
[Fact] public async Task DisplayName_WithControlCharacter_IsRejected() // "a\u0007b", and "a\u0085b"
[Fact] public async Task DisplayName_80CharactersAndNull_AreAccepted() // new string('ж', 80); null
[Fact] public async Task Status_UnknownValue_IsRejected()              // raw SQL: UPDATE "Users" SET "Status" = 'Archived' WHERE "Id" = {id}
[Fact] public async Task PhotoKey_SameKeyForTwoUsers_IsRejected()
[Fact] public async Task PhotoKey_NullForManyUsers_IsAccepted()
```

- [ ] **Step 4: Run them**

Run: `test UserSchemaTests`
Expected: the build fails because `User.DisplayName` does not exist.

- [ ] **Step 5: Implement**

- `User`: add `DisplayName` and `PhotoKey` (both `string?`).
- `UserConfiguration`: `HasMaxLength(80)` and `HasMaxLength(256)`; a unique index on `PhotoKey`; in `ToTable(table => ...)` two check constraints:
  - `CK_Users_DisplayName`: `"DisplayName" IS NULL OR (char_length("DisplayName") BETWEEN 1 AND 80 AND "DisplayName" !~ '[\x01-\x1f\x7f-\x9f]')`
  - `CK_Users_Status`: `"Status" IN ('Pending', 'Active', 'Blocked', 'Deleting', 'Deleted')`
- Run `dotnet ef migrations add UserProfile --project INFRA --startup-project API`. Read the generated migration: it must only add the two columns, the index and the two checks.

- [ ] **Step 6: Run all tests and the model check**

Run: `test all`, then `dotnet ef migrations has-pending-model-changes --project INFRA --startup-project API`.
Expected: PASS; "No changes have been made to the model since the last migration."

- [ ] **Step 7: Commit** as `feat(users): add display name and photo key columns with database checks`

---

### Task 2: Photo storage boundary and the local-disk backend

**Files:**
- Create: `APP/Storage/IPhotoStorage.cs`, `APP/Models/PhotoObjectRead.cs`, `INFRA/Storage/PhotoStorageOptions.cs`, `INFRA/Storage/LocalPhotoStorage.cs`, `API/Users/PhotoStorageValidator.cs`, `TESTS/Users/LocalPhotoStorageTests.cs`, `TESTS/Users/StorageOptionsTests.cs`
- Modify: `INFRA/DependencyInjection.cs`, `API/DependencyInjection.cs`, `TESTS/RegistrationTestFactory.cs`, `TESTS/Auth/BrowserProtectionTests.cs:210`

**Interfaces:**
- Produces:
  - `IPhotoStorage.ReadAsync(string key, CancellationToken ct) : Task<PhotoObjectRead>`
  - `abstract record PhotoObjectRead { sealed record Found(Stream Content); sealed record NotFound; sealed record Unavailable }`, in the style of `AccessDecision`. The caller disposes `Found.Content`.
  - `PhotoStorageOptions` (section `PhotoStorage`): `Backend` (`PhotoStorageBackend.S3` default, `PhotoStorageBackend.Local`), `LocalRoot`, and `S3` with `ServiceUrl`, `Region`, `Bucket`, `AccessKey`, `SecretKey`, `ForcePathStyle`, `TimeoutSeconds` (default 5), `MaxErrorRetry` (default 2)
  - `RegistrationTestFactory.PhotoRoot : string`, a fresh temp folder per factory

- [ ] **Step 1: Write the failing tests**

`LocalPhotoStorageTests` (no host; build `LocalPhotoStorage` over a temp folder):

```csharp
[Fact] public async Task ExistingFile_ReturnsFoundWithBytes()
[Fact] public async Task MissingFile_ReturnsNotFound()
[Theory, InlineData("../outside.webp"), InlineData("a/b.webp"), InlineData("a\\b.webp"), InlineData(".."), InlineData(".")]
public async Task KeyLeavingRoot_ReturnsNotFound(string key)
// put a real file at Path.Combine(root, "..", "outside.webp") first and assert it is not returned (Review Focus 3)
[Fact] public async Task RootIsAFile_ReturnsUnavailable() // LocalRoot points at a file, so the read throws an I/O error
```

`StorageOptionsTests` (`IClassFixture<RegistrationTestFactory>`):

```csharp
[Fact] public void LocalBackendOutsideDevelopment_FailsAtStart()
// factory.WithWebHostBuilder(b => b.UseEnvironment("Production")) with Backend=Local; CreateClient() throws OptionsValidationException
[Fact] public void S3BackendWithoutBucket_FailsAtStart()
```

- [ ] **Step 2: Run them**

Run: `test LocalPhotoStorageTests`
Expected: the build fails because `LocalPhotoStorage` does not exist.

- [ ] **Step 3: Implement**

- `LocalPhotoStorage(IOptions<PhotoStorageOptions>)`: a key that does not match `^[A-Za-z0-9_.-]+$`, or equals `.` or `..`, is `NotFound`. Open with `FileStream` (`FileMode.Open`, `FileAccess.Read`, `FileShare.Read`, `useAsync: true`). `FileNotFoundException` and `DirectoryNotFoundException` give `NotFound`. Any other `IOException` or `UnauthorizedAccessException` gives `Unavailable`.
- `INFRA/DependencyInjection`: bind `PhotoStorage`. Register `IPhotoStorage` as a singleton through a factory that picks the backend from `Backend`. Task 3 adds the S3 branch; until then, S3 throws `NotSupportedException` at resolve time.
- `API/Users/PhotoStorageValidator : IValidateOptions<PhotoStorageOptions>` (takes `IHostEnvironment`, like `AuthConfigurationValidator`): `Local` is allowed only when `IsDevelopment()` and needs `LocalRoot`; `S3` needs `Bucket`, `AccessKey` and `SecretKey`. Register it in `AddApi` with `ValidateOnStart()`.
- `RegistrationTestFactory`: add `PhotoStorage:Backend=Local`, `PhotoStorage:LocalRoot=<PhotoRoot>`, `PUBLIC_API_BASE_URL=https://api.example.test`, `UserProfile:SelfReadPermitPerMinute=10000`, `UserProfile:ForeignReadPermitPerMinute=10000` (the last three are read from Task 4 on). Delete `PhotoRoot` in `DisposeAsync`.
- `BrowserProtectionTests` line 210 (`UseEnvironment("Production")`): add `PhotoStorage:Backend=S3` with a placeholder bucket and keys, because Local is refused outside Development.

- [ ] **Step 4: Run all tests**

Run: `test all`
Expected: PASS.

- [ ] **Step 5: Commit** as `feat(users): add the photo storage boundary with a local-disk backend`

---

### Task 3: S3 backend

**Files:**
- Create: `INFRA/Storage/S3PhotoStorage.cs`, `TESTS/Users/FlociFixture.cs`, `TESTS/Users/S3PhotoStorageTests.cs`
- Modify: `INFRA/DependencyInjection.cs`, `INFRA/*.csproj` (package)

**Interfaces:**
- Consumes: `IPhotoStorage`, `PhotoObjectRead`, `PhotoStorageOptions` (Task 2).
- Produces:
  - `S3PhotoStorage(IAmazonS3 s3, IOptions<PhotoStorageOptions> options) : IPhotoStorage`
  - `FlociFixture : IAsyncLifetime` with `ServiceUrl`, `AccessKey`, `SecretKey`, `Bucket` (`profile-photos`), `PutAsync(string key, byte[] bytes)`, built on `new FlociBuilder("floci/floci:2.7.0")` (`GetEndpoint()`, `AccessKey`, `SecretKey`, `Region`). It creates the bucket on start.

- [ ] **Step 1: Add the package**

Run: `dotnet add INFRA package AWSSDK.S3` (latest stable 4.x).

- [ ] **Step 2: Write the failing tests** in `S3PhotoStorageTests` (`IClassFixture<FlociFixture>`; build `S3PhotoStorage` directly over an `AmazonS3Client` for the fixture)

```csharp
[Fact] public async Task ExistingObject_ReturnsFoundWithBytes()
[Fact] public async Task MissingKey_ReturnsNotFound()
[Fact] public async Task MissingBucket_ReturnsUnavailable()   // Bucket = "no-such-bucket"
[Fact] public async Task ServerDown_ReturnsUnavailable()      // ServiceUrl = "http://127.0.0.1:1"; must finish in under 15 s
```

- [ ] **Step 3: Run them**

Run: `test S3PhotoStorageTests`
Expected: the build fails because `S3PhotoStorage` does not exist.

- [ ] **Step 4: Implement**

- `S3PhotoStorage.ReadAsync`: `GetObjectAsync(bucket, key)` and return `Found(response.ResponseStream)` without buffering. An `AmazonS3Exception` with `ErrorCode == "NoSuchKey"` gives `NotFound`. Any other `AmazonServiceException`, `AmazonClientException`, `HttpRequestException`, or a timeout not caused by the caller's token, gives `Unavailable`. The caller's cancellation propagates.
- `INFRA/DependencyInjection`: the S3 branch builds one singleton `AmazonS3Client` from `BasicAWSCredentials` and an `AmazonS3Config`. That config uses `ServiceURL` when `ServiceUrl` is set and `RegionEndpoint.GetBySystemName(Region)` otherwise, plus `ForcePathStyle`, `Timeout = TimeSpan.FromSeconds(TimeoutSeconds)` and `MaxErrorRetry`.

- [ ] **Step 5: Run all tests**

Run: `test all`
Expected: PASS.

- [ ] **Step 6: Commit** as `feat(users): add the S3 photo storage backend`

---

### Task 4: Profile read route

**Files:**
- Create: `APP/Services/IUserProfileService.cs`, `APP/Services/UserProfileService.cs`, `APP/Models/UserProfileRow.cs`, `APP/Models/UserPhotoRow.cs`, `APP/Models/ProfileReadResult.cs`, `APP/Models/UserProfileOptions.cs`, `APP/Audit/UserProfileAudit.cs`, `API/Controllers/UsersController.cs`, `API/Contracts/UserProfileResponse.cs`, `API/Users/UserProfileMapper.cs`, `API/Users/PublicApiOptions.cs`, `TESTS/Users/UserProfileTestKit.cs`, `TESTS/Users/ProfileReadTests.cs`, `TESTS/Users/UserProfileMapperTests.cs`
- Modify: `APP/Repositories/IUserRepository.cs`, `INFRA/Repositories/UserRepository.cs`, `APP/DependencyInjection.cs`, `API/DependencyInjection.cs`, `TESTS/Authorization/AuthorizationTestKit.cs` (`UnavailableUserRepository` gets the two new methods, both throwing)

**Interfaces:**
- Consumes: `User.DisplayName`, `User.PhotoKey` (Task 1); `IRbacAuthorizer`, `AccessDecision` (existing).
- Produces:
  - `IUserRepository.FindProfileAsync(Guid id, CancellationToken ct) : Task<UserProfileRow?>` and `FindPhotoAsync(Guid id, CancellationToken ct) : Task<UserPhotoRow?>`, both `AsNoTracking` with a SQL `Select` into the record
  - `UserProfileRow(Guid Id, string Email, string? DisplayName, string? PhotoKey, UserStatus Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)`, `UserPhotoRow(Guid Id, UserStatus Status, string? PhotoKey)`
  - `abstract record ProfileReadResult(bool IsSelf)` with `Found(bool IsSelf, UserProfileRow Row)`, `Denied(bool IsSelf)`, `NotFound(bool IsSelf)`, `Unavailable(bool IsSelf)`
  - `IUserProfileService.GetProfileAsync(Guid actorUserId, string targetUserId, CancellationToken ct) : Task<ProfileReadResult>`
  - `UserProfileOptions` (section `UserProfile`): `SelfReadPermitPerMinute` (120), `ForeignReadPermitPerMinute` (60)
  - `UserProfileAudit.ProfileRead(string operation, bool? isSelf, Guid? actorUserId, string? targetUserId, string result, string? category, double durationMs)`. It logs at `Error` when `result == "inconsistent"` and at `Information` otherwise, with the template `UserProfile audit EventName={EventName} Operation={Operation} Scope={Scope} ActorUserId={ActorUserId} TargetUserId={TargetUserId} Result={Result} Category={Category} DurationMs={DurationMs}`. `EventName` is `ProfileRead`; `Scope` is `self`, `foreign` or empty.
  - `UserProfileMapper.ToResponse(UserProfileRow row, string publicApiBaseUrl) : UserProfileResponse`
  - `UsersController.UserIdPattern = "^[A-Za-z0-9_-]{1,128}$"` and the private `IsSelf(string targetUserId, Guid actor)` rule. Task 6 reuses both.
  - Test kit: `UserProfileTestKit.CreateCallerAsync(RegistrationTestFactory factory, params string[] usersActions) : Task<(Guid Id, string Cookie)>`, `SetProfileAsync(IServiceProvider services, Guid userId, string? displayName, string? photoKey)`, `WritePhoto(RegistrationTestFactory factory, string key, byte[] bytes)`

- [ ] **Step 1: Write the test kit** in `UserProfileTestKit.cs`

`CreateCallerAsync` with no actions creates an active user with no role. With actions, it does this:
1. Creates a role with `RbacTestKit.CreateRoleAsync`.
2. Adds a `Grant` for the `users` permission with exactly those actions, as `PermissionAdminTests` does at line 265.
3. Bumps the version with `UPDATE "RbacPolicyStates" SET "Version" = "Version" + 1 WHERE "Id" = 1`, so the cached snapshot reloads.
4. Creates the user with `RbacTestKit.CreateUserWithRolesAsync`.

The cookie comes from `factory.AccessCookie(id)`. Requests go through `RbacTestKit.SendAsync(client, HttpMethod.Get, path, cookie)`.

- [ ] **Step 2: Write the failing tests** in `ProfileReadTests.cs` (`IClassFixture<RegistrationTestFactory>`) and `UserProfileMapperTests.cs`

```csharp
[Fact] public async Task Own_WithRead_Returns200WithExactlySevenFields()
// names as a set: id, email, displayName, photoUrl, status, createdAt, updatedAt; status "active";
// createdAt ends with "+00:00" or "Z"; raw body contains no "passwordHash", "photoKey" or the key value
[Fact] public async Task Own_NoNameNoPhoto_KeepsNullFields()          // Review Focus 1: displayName and photoUrl are JsonValueKind.Null
[Fact] public async Task Own_WithPhoto_PhotoUrlIsApiUrl()             // "https://api.example.test/users/{id}/photo"
[Fact] public async Task Foreign_WithReadAndReadAny_Returns200SameFields()
[Theory, InlineData("own"), InlineData("foreign"), InlineData("invented")]
public async Task NoRead_Returns403(string target)                     // AssertErrorAsync(..., Forbidden, "permission_denied")
[Fact] public async Task ReadOnly_ForeignExistingAndInvented_SameBody403()   // the two raw bodies are equal
[Fact] public async Task ReadOnly_OwnIdUppercase_Returns403()
[Fact] public async Task BothRights_InventedGuid_Returns404()
[Fact] public async Task BothRights_WellFormedNotGuid_Returns404()     // "abc_1"
[Theory, InlineData("a%20b"), InlineData("a%2Fb"), InlineData("%2e%2e"), InlineData("%C3%BC")]  // Review Focus 2 + "ü"
public async Task MalformedId_WithRead_Returns400(string id)          // also new string('a', 129)
[Fact] public async Task MalformedId_Guest_Returns401()
[Fact] public async Task MalformedId_NoRead_Returns403()
[Theory, InlineData(UserStatus.Pending), InlineData(UserStatus.Active), InlineData(UserStatus.Blocked),
         InlineData(UserStatus.Deleting), InlineData(UserStatus.Deleted)]
public async Task TargetInAnyStatus_IsVisible(UserStatus status)      // with a photo key: photoUrl null only for Deleting/Deleted
[Theory, InlineData(UserStatus.Pending), InlineData(UserStatus.Blocked), InlineData(UserStatus.Deleting), InlineData(UserStatus.Deleted)]
public async Task CallerNotActive_Returns401(UserStatus status)       // and a cookie for a user that does not exist
[Fact] public async Task ReadAnyUnavailable_Returns503()              // "authorization_unavailable"
// a test IRbacAuthorizer wraps ActivatorUtilities.CreateInstance<RbacAuthorizer>(sp) and returns Unavailable("rbac_snapshot", null) for read_any only
[Fact] public async Task LookupDatabaseDown_Returns503()              // "service_unavailable"
// a test IUserRepository wraps the real UserRepository and throws new NpgsqlException("down") from FindProfileAsync only
[Fact] public async Task Audit_ForeignSuccess_DeniedReadAny_NotFound_RbacDown()
// WithLogs: lines contain "EventName=ProfileRead Operation=profile Scope=foreign" plus
// "TargetUserId={id} Result=success", "Result=denied Category=read_any" with an empty TargetUserId,
// "Result=not_found", "Result=unavailable Category=rbac"; no line for an own success;
// across all captured lines: no email, no display name, no photo key, no "access_token="
```

Also in `ProfileReadTests`: `PublicApiBaseUrlNotHttps_FailsAtStart` (`factory.WithSettings` with `PUBLIC_API_BASE_URL=http://api.example.test`; `CreateClient()` throws `OptionsValidationException`).

`UserProfileMapperTests`: `TrailingSlashBaseUrl_NoDoubleSlash` (Review Focus 4: `"https://api.example.test/"` → `https://api.example.test/users/{id}/photo`), and `DeletingWithKey_PhotoUrlNull`.

- [ ] **Step 3: Run them**

Run: `test ProfileReadTests`
Expected: the build fails because `UserProfileMapper` does not exist.

- [ ] **Step 4: Implement**

- `UserProfileService.GetProfileAsync`, the order is fixed (§5):
  1. `isSelf = string.Equals(targetUserId, actorUserId.ToString("D"), StringComparison.Ordinal)`.
  2. When not self, call `AuthorizeAsync(actorUserId, RbacCatalog.UsersPermission, "read_any", ct)`: `Denied` gives `Denied`, `Unavailable` gives `Unavailable`.
  3. `Guid.TryParseExact(targetUserId, "D", out var id)` failing gives `NotFound`.
  4. `FindProfileAsync(id)` returning null gives `NotFound`, otherwise `Found`.

  Register it as scoped and `UserProfileAudit` as a singleton in `AddApplication`. Bind `UserProfileOptions`.
- `PublicApiOptions.BaseUrl`, set from `configuration["PUBLIC_API_BASE_URL"]` with the trailing `/` trimmed. Validate: `Uri.TryCreate(..., UriKind.Absolute)`, scheme `https`, no query, no fragment. Use `ValidateOnStart()`.
- `UserProfileMapper.ToResponse`: `Id` is `row.Id.ToString("D")`. `Status` is `row.Status.ToString().ToLowerInvariant()`. Timestamps get `.ToUniversalTime()`. `PhotoUrl` is null when `PhotoKey` is null or the status is `Deleting`/`Deleted`, otherwise `$"{baseUrl}/users/{row.Id:D}/photo"`.
- `UsersController` (`[ApiController]`, `[Route("users")]`, `Actor` as in `RbacAdminController`):

```csharp
[HttpGet("{userId}")]
[RequirePermission(RbacCatalog.UsersPermission, "read")]
public async Task<IActionResult> GetProfile([FromRoute, RegularExpression(UserIdPattern)] string userId, CancellationToken ct)
```

  The action maps `Found` → 200, `Denied` → 403 `PermissionDenied`, `NotFound` → 404 `NotFound`, `Unavailable` → 503 `AuthorizationUnavailable`. It writes the audit line of §8 for each case except an own success. `DurationMs` comes from `TimeProvider.GetTimestamp()` at action start and `GetElapsedTime(start).TotalMilliseconds`. Add `[ProducesResponseType]` for every code.

- [ ] **Step 5: Run all tests**

Run: `test all`
Expected: PASS, including `RouteDeclarationTests` and `/health` (the new route has one valid declaration).

- [ ] **Step 6: Commit** as `feat(users): read the safe profile with own and foreign access`

---

### Task 5: Photo route

**Files:**
- Create: `APP/Models/PhotoReadResult.cs`, `TESTS/Users/PhotoReadTests.cs`, `TESTS/Users/S3PhotoEndToEndTests.cs`
- Modify: `APP/Services/IUserProfileService.cs`, `APP/Services/UserProfileService.cs`, `API/Controllers/UsersController.cs`

**Interfaces:**
- Consumes: `IPhotoStorage`, `PhotoObjectRead` (Task 2); `FlociFixture` (Task 3); `FindPhotoAsync`, `UserProfileAudit`, the test kit, `UserIdPattern` (Task 4).
- Produces:
  - `abstract record PhotoReadResult(bool IsSelf)` with `Found(bool IsSelf, Stream Content)`, `Denied`, `NotFound`, `RbacUnavailable`, `StorageUnavailable`, `ObjectMissing`
  - `IUserProfileService.GetPhotoAsync(Guid actorUserId, string targetUserId, CancellationToken ct) : Task<PhotoReadResult>`

- [ ] **Step 1: Write the failing tests** in `PhotoReadTests.cs` (`IClassFixture<RegistrationTestFactory>`; photos are written into `factory.PhotoRoot` with `WritePhoto`)

```csharp
[Fact] public async Task Own_WithPhoto_ReturnsBytesAndHeaders()
// 200, body equals the written bytes, Content-Type "image/webp", X-Content-Type-Options "nosniff",
// Cache-Control "private, max-age=300", no Content-Disposition, no ETag
[Fact] public async Task Foreign_WithReadAndReadAny_ReturnsPhoto()
[Fact] public async Task ReadOnly_Foreign_Returns403()                 // before any lookup: same body for an invented id
[Fact] public async Task NoKey_Returns404()
[Theory, InlineData(UserStatus.Deleting), InlineData(UserStatus.Deleted)]
public async Task DeletingOrDeleted_Returns404WithoutStorage(UserStatus status)  // key and file exist; 404 proves storage was not read
[Fact] public async Task KeyWithoutObject_Returns503AndErrorEvent()    // "service_unavailable"; log line contains "Result=inconsistent Category=photo_object_missing"
[Fact] public async Task StorageUnavailable_Returns503()               // a test IPhotoStorage that returns Unavailable; log "Result=unavailable Category=storage"
[Fact] public async Task MalformedId_WithRead_Returns400()
[Fact] public async Task Audit_ForeignPhotoSuccess_IsLogged_NoKeyInLogs()  // "Operation=photo Scope=foreign" "Result=success"; no line contains the key
```

`S3PhotoEndToEndTests` (`IClassFixture<RegistrationTestFactory>`, `IClassFixture<FlociFixture>`): `factory.WithSettings(...)` with `PhotoStorage:Backend=S3` and the fixture's URL, keys, bucket and `ForcePathStyle=true`. `Own_PhotoFromS3_ReturnsBytes` puts an object with `FlociFixture.PutAsync`, sets the key, and expects 200 with the same bytes.

- [ ] **Step 2: Run them**

Run: `test PhotoReadTests`
Expected: FAIL: the photo route answers 404 because it does not exist.

- [ ] **Step 3: Implement**

- `UserProfileService.GetPhotoAsync`: same steps 1–3 as `GetProfileAsync`. Then `FindPhotoAsync(id)`: a null row, a null key, or a `Deleting`/`Deleted` status gives `NotFound`, with no storage call. Then `ReadAsync(key)`: `Found` gives `Found`, `NotFound` gives `ObjectMissing`, `Unavailable` gives `StorageUnavailable`.
- `UsersController.GetPhoto`, on `[HttpGet("{userId}/photo")]` with the same `[RequirePermission]` and parameter validation:
  - On `Found`, set `X-Content-Type-Options: nosniff` and `Cache-Control: private, max-age=300`, then `return File(content, "image/webp")` with no download name. The result disposes the stream.
  - `ObjectMissing` and `StorageUnavailable` return 503 `ServiceUnavailable`.
  - Audit as in §8, with `Operation=photo`.

- [ ] **Step 4: Run all tests**

Run: `test all`
Expected: PASS.

- [ ] **Step 5: Commit** as `feat(users): serve the profile photo through the protected API route`

---

### Task 6: Rate limits

**Files:**
- Create: `TESTS/Users/ProfileRateLimitTests.cs`
- Modify: `API/DependencyInjection.cs`, `API/Controllers/UsersController.cs`

**Interfaces:**
- Consumes: `UserProfileOptions`, `UserProfileAudit` (Task 4); the self rule and `UserIdPattern` (Task 4).
- Produces: rate-limit policies `users-profile` and `users-photo`.

- [ ] **Step 1: Write the failing tests** (`IClassFixture<RegistrationTestFactory>`, `factory.WithSettings` with `UserProfile:SelfReadPermitPerMinute=3`, `UserProfile:ForeignReadPermitPerMinute=2`, and `WithLogs` where needed)

```csharp
[Fact] public async Task Own_FourthProfileRead_Returns429WithRetryAfter()     // body code "too_many_requests"
[Fact] public async Task Foreign_ThirdProfileRead_Returns429()
[Fact] public async Task ProfileBudgetUsedUp_PhotoStillAllowed()             // and the other way round
[Fact] public async Task OwnBudgetUsedUp_ForeignStillAllowed()               // separate self and foreign partitions
[Fact] public async Task GuestRequests_DoNotUseUpUserBudget()                // Review Focus 5: 5 guest requests (401), then 3 own reads still 200
[Fact] public async Task RateLimited_IsAudited()                             // "Operation=profile Scope=self" "Result=rate_limited"; no TargetUserId
```

- [ ] **Step 2: Run them**

Run: `test ProfileRateLimitTests`
Expected: FAIL: every request answers 200.

- [ ] **Step 3: Implement**

- `AddApi`: add the two policies through one partition function `UserReadPartition(HttpContext context, string policy)`:
  - Signed-in caller (`sub` present): `{policy}:self:{sub}` with the self limit, or `{policy}:foreign:{sub}` with the foreign limit. Self is decided by the same ordinal compare on `RouteValues["userId"]`.
  - Otherwise: `{policy}:ip:{RemoteIpAddress}` with the foreign limit.
  - Fixed one-minute window, `QueueLimit = 0`.
- `OnRejected`: for `users-profile`/`users-photo`, call `UserProfileAudit.ProfileRead(...)` with `result = "rate_limited"`, the actor from `sub` when present, scope self/foreign/null, and no target.
- `UsersController`: `[EnableRateLimiting("users-profile")]` on `GetProfile`, `[EnableRateLimiting("users-photo")]` on `GetPhoto`.

- [ ] **Step 4: Run all tests**

Run: `test all`
Expected: PASS. The factory's 10000 limits keep the other test classes unaffected.

- [ ] **Step 5: Commit** as `feat(users): limit profile and photo reads per user`

---

### Task 7: Compose, documentation and final check

**Files:**
- Modify: `compose.yaml`, `.env.example`, `API/appsettings.Development.json`, `.gitignore`, `docs/openapi.yaml`, `README.md`, `CLAUDE.md`

- [ ] **Step 1: Compose and settings**

- `compose.yaml` per §10:
  - `floci`: `floci/floci:2.7.0`, port `127.0.0.1:4566:4566`, a `floci-data` volume on `/app/data`, and a health check on `/_floci/health` (the image's own one if Task 1 found it, otherwise a compose `healthcheck`).
  - `floci-init`: the pinned image from Task 1 Step 2. It sends `PUT http://floci:4566/profile-photos`, waits for `floci` to be healthy, and exits.
  - `api`: the `PhotoStorage__*` S3 variables of §10 and `PUBLIC_API_BASE_URL`, plus `depends_on: floci-init: condition: service_completed_successfully`.
- `appsettings.Development.json`: `PhotoStorage: { Backend: "Local", LocalRoot: ".data/photos" }` and `"PUBLIC_API_BASE_URL": "https://localhost:7135"`. Add `.data/` to `.gitignore`.
- `.env.example`: the new variables with placeholder values.

- [ ] **Step 2: Documentation**

- `docs/openapi.yaml`: tag `Users`; both paths with the cookie security scheme; the `userId` path parameter with the pattern and `maxLength: 128`; the `UserProfile` schema with the seven required properties (`displayName` and `photoUrl` nullable, `status` enum of the five values, timestamps `format: date-time`); `image/webp` 200 for the photo with the three headers; 400/401/403/404/429/503 for both.
- `README.md`: the two routes, `docker compose up -d db mailpit floci floci-init`, the storage settings, and the production S3 rights `s3:GetObject` + `s3:ListBucket` (§6.5).
- `CLAUDE.md` Architecture: `APP/Storage/` (`IPhotoStorage`), `INFRA/Storage/` (local and S3 backends), `UserProfileService`, `UserProfileAudit`, `UsersController` and `API/Users/` (mapper, options, storage validator), the `Users/` test folder with `FlociFixture`, and the `AWSSDK.S3` package in Infrastructure.

- [ ] **Step 3: Final verification**

Run each and read the output:
- `test all` → PASS.
- `dotnet format FEDept.BackendCourse.GroupA1.Api.Template.sln --verify-no-changes` → only the known ENDOFLINE noise.
- `dotnet ef migrations has-pending-model-changes --project INFRA --startup-project API` → no changes.
- `npx --yes @redocly/cli@latest lint docs/openapi.yaml --extends=minimal` → no new warnings against the run before Step 2 (record the baseline first).
- `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --collect:"XPlat Code Coverage" --results-directory ./TestResults`, then `grep -o 'line-rate="[0-9.]*"' TestResults/*/coverage.cobertura.xml | head -1` → `line-rate` ≥ 0.80.
- `docker compose up -d --build`, put a file into the bucket with `curl -X PUT --data-binary @photo.webp http://127.0.0.1:4566/profile-photos/<key>`, set its key on a user in the database, sign in, then `GET /users/{id}/photo` with the cookie → 200 `image/webp`. `docker compose down` afterwards.

Expected: all as written. If coverage is below 0.80, the task is not done: report the number and the main uncovered classes.

- [ ] **Step 4: Commit** as `docs(users): document profile read, photo storage and compose Floci`

---

## Acceptance map

| Spec | Task |
|---|---|
| §5 chain and order | 4, 5, 6 |
| §6.1–6.3 routes, format, safe profile | 4, 5 |
| §6.4–6.5 service, repository, storage, options | 2, 3, 4, 5 |
| §6.6 `PUBLIC_API_BASE_URL` | 4 |
| §6.7 rate limit | 6 |
| §7 schema | 1 |
| §8 audit | 4, 5, 6 |
| §10 compose and test infrastructure | 1 (check), 2, 3, 5, 7 |
| §11 tests | 1–6 |
| §12 acceptance | 7 |
