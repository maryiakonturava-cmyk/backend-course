# 2.1.2 Authorization Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every protected operation goes through one chain in a fixed order, a route with a missing or wrong declaration is closed, and the response codes and audit lines match assignment 2.1.2.

**Architecture:** The ASP.NET Core authentication and authorization middleware stay. One new middleware checks route declarations before them, `CsrfMiddleware` moves between them, and a second authorization handler accepts receipts. `RouteAccess` is the only code that interprets declarations.

**Tech Stack:** .NET 10, ASP.NET Core authorization, xUnit, `WebApplicationFactory`, Testcontainers PostgreSQL. No new packages.

**Spec:** [../specs/2-1-2-authorization.md](../specs/2-1-2-authorization.md). "§" below points to it.

## Global Constraints

- Work on branch `feat/2-1-3-rbac`. There is no schema change and no migration.
- `dotnet test` needs Docker running. If `docker version` shows no server, stop and say so. Do not skip verification.
- Codes: `invalid_session` 401; `permission_denied`, `ownership_denied`, `csrf_rejected` 403; `authorization_unavailable` 503. `service_unavailable` stays for failures inside a handler.
- Authorization responses contain only `code` and `message`. Log lines contain no token, cookie, header value, receipt, exception message or list of roles.
- Application gets no EF Core or ASP.NET Core types. Services are registered in `DependencyInjection.cs`, never in `Program.cs`.
- A singleton never takes a scoped service. `ValidateScopes` and `ValidateOnBuild` stay on.
- The existing tests are the safety net. Change one only where a task names it.
- Every commit message ends with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Stage only the files of the task: `.claude/skills/` and other untracked documents are not part of this work.

Short names used below:

- `API` = `src/FEDept.BackendCourse.GroupA1.Api.Template`
- `APP` = `src/FEDept.BackendCourse.GroupA1.Api.Template.Application`
- `TESTS` = `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests`
- `test <Filter>` = `dotnet test TESTS --filter FullyQualifiedName~<Filter>`
- `test all` = `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln`

## Review Focus

Inputs the spec implies but does not list. Each has a test in the task named.

1. A receipt header sent to a route that declares no receipt must change nothing: the request is still **401** without a session (Task 4).
2. A blank receipt header must not skip the session check (Task 4).
3. A public `POST` with a damaged access cookie and a foreign `Origin` must still get **403** `csrf_rejected` after the reorder (Task 2).
4. An expired token with a foreign `Origin` must get **401**, so the client knows to refresh (Task 2).
5. A declaration with odd letter case is valid, and one with stray spaces is not (Task 3).

---

### Task 1: RBAC decision: codes, policy version and category

**Files:**
- Create: `API/Authorization/RouteAccess.cs`, `TESTS/Authorization/AuthorizationTestKit.cs`, `TESTS/Authorization/AuthorizationAuditTests.cs`
- Modify: `APP/Models/AccessDecision.cs`, `APP/Services/RbacAuthorizer.cs`, `APP/Audit/RbacAudit.cs`, `API/Authorization/PermissionAuthorizationHandler.cs`, `API/Authorization/RbacAuthorizationResultHandler.cs`, `API/Contracts/ErrorResponse.cs`
- Modify tests in `TESTS/Rbac/`: `RbacProtectedTestController.cs`, `AccessCheckTests.cs:51`, `RoleAdminTests.cs:195-196`, `PermissionAdminTests.cs:138-141`, `RbacStartupServiceTests.cs:46`

**Interfaces:**
- Produces:
  - `AccessDecision.Allowed(long PolicyVersion)`, `.Denied(long PolicyVersion)`, `.Unavailable(string Dependency, long? PolicyVersion)` (§7.3)
  - `ErrorResponses.PermissionDenied` (renamed from `Forbidden`) and `ErrorResponses.AuthorizationUnavailable`, with the messages of §7.2
  - `RbacAudit.AccessRejected(Guid actorUserId, string? permission, string? action, string? operation, long? policyVersion, string result, string category)`
  - `RbacAudit.AccessAllowed(Guid actorUserId, string permission, string action, string? operation, long policyVersion)`
  - `RouteAccess.IsStateChanging(HttpRequest request) : bool`, true for every method except GET, HEAD, OPTIONS and TRACE
  - Test route `POST /test/rbac/users/{userId}`, declared `users@update`, with the same counter, 404 and 200 as the GET
  - Test kit: `UnavailableUserRepository`, `WithUsersDown(...)`, `WithPolicyDown(...)`, `WithLogs(...)`, `AssertErrorAsync(HttpResponseMessage, HttpStatusCode, string code)`

- [ ] **Step 1: Check the baseline**

Run: `docker version`, then `test all`.
Expected: Docker reports a server and every test passes. If a test already fails, stop and report it.

- [ ] **Step 2: Write the test kit** in `TESTS/Authorization/AuthorizationTestKit.cs` (`internal static class AuthorizationTestKit`)

- `UnavailableUserRepository : IUserRepository`: every method throws `TimeoutException("users down")`. It is not an Npgsql error on purpose, because §7.2 asks for every exception.
- `FailingPolicyRepository(IRbacPolicyRepository inner, bool failVersion) : IRbacPolicyRepository`: `GetVersionAsync` throws `TimeoutException` when `failVersion` is true, `LoadSnapshotAsync` throws it when false, and the rest forwards to `inner`.
- `WithUsersDown(this RegistrationTestFactory, CapturingLoggerProvider? logs = null)`, `WithPolicyDown(this RegistrationTestFactory, bool failVersion, CapturingLoggerProvider? logs = null)` and `WithLogs(this RegistrationTestFactory, CapturingLoggerProvider logs)` return a `WebApplicationFactory<Program>`. Each adds the test controllers as `RbacTestKit.WithTestControllers` does. The first two replace the repository with `RemoveAll` and `AddScoped`. The real policy repository to wrap is `new RbacPolicyRepository(db)`.
- Create users and roles through the plain `factory.Services`. Every app made from one factory shares its database and JWT keys. A token for a request comes from `factory.Services.GetRequiredService<ITokenService>().Issue(userId).AccessToken`, so no login is needed.

- [ ] **Step 3: Write the failing tests** in `AuthorizationAuditTests.cs` (`IClassFixture<RegistrationTestFactory>`)

```csharp
[Theory]
[InlineData(true, "rbac_version")]
[InlineData(false, "rbac_snapshot")]
public async Task PolicyUnavailable_Returns503_LogsDependency_HandlerNotCalled(bool failVersion, string category)
// user with the `user` role, GET /test/rbac/users/{user.Id} through WithPolicyDown(failVersion, logs)
await AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "authorization_unavailable");
Assert.Equal(0, RbacProtectedTestController.CallsFor(user.Id));
Assert.Contains(logs.Messages, line => line.Contains($"EventName=AccessRejected ActorUserId={user.Id} Permission=users Action=read", Ordinal)
    && line.Contains($"Result=unavailable Category={category}", Ordinal));

[Fact]
public async Task NoPermission_LogsVersionAndCategory()
// user whose only role has no grants
await AssertErrorAsync(response, HttpStatusCode.Forbidden, "permission_denied");
// version = await RbacTestKit.GetVersionAsync(factory.Services)
Assert.Contains(logs.Messages, line => line.Contains($"EventName=AccessRejected ActorUserId={user.Id}", Ordinal)
    && line.Contains($"PolicyVersion={version} Result=denied Category=permission_denied", Ordinal)
    && line.Contains("RequestId:", Ordinal));

[Fact]
public async Task AllowedPost_IsLogged_AllowedGetIsNot()
// user with the `user` role: GET first, assert 200 and no line with "EventName=AccessAllowed ActorUserId={user.Id}";
// then POST, assert 200 and exactly one line that contains both:
$"EventName=AccessAllowed ActorUserId={user.Id} Permission=users Action=update"
$"PolicyVersion={version} Result=allowed"
```

Update the named existing tests: `forbidden` becomes `permission_denied` (the message does not change), the two `PermissionAdminTests` assertions become `Assert.IsType<AccessDecision.Allowed>` and `Assert.IsType<AccessDecision.Denied>`, and the stub returns `new AccessDecision.Denied(0)`.

- [ ] **Step 4: Run them**

Run: `test AuthorizationAuditTests`
Expected: the build fails because `AccessDecision.Denied(long)` and the new test route do not exist.

- [ ] **Step 5: Implement**

- `RbacAuthorizer.AuthorizeAsync`: read the version in its own `try`, so its failure gives `Unavailable("rbac_version", null)`. A null snapshot, or an exception from the cache or from `GetRoleIdsAsync`, gives `Unavailable("rbac_snapshot", version)`. Use `snapshot.Version` for `Allowed` and `Denied`. Cancellation still propagates. `IsPolicyAvailableAsync` keeps its behavior.
- `RbacAudit`: in the `AccessRejected` line, `PolicyVersion` comes before `Result` and `Category` after it, so the existing audit tests still match. `AccessAllowed` writes the same fields with `Result=allowed` and no `Category`.
- `PermissionAuthorizationHandler`: on `Allowed`, succeed and call `AccessAllowed` only when `RouteAccess.IsStateChanging` is true. On `Denied` the category is `permission_denied`. On `Unavailable` it is the dependency. Keep the two failure-reason constants, because the result handler reads them.

- [ ] **Step 6: Run all tests**

Run: `test all`
Expected: PASS.

- [ ] **Step 7: Commit** as `feat(authorization): report policy version, dependency and 2.1.2 error codes`

---

### Task 2: Identity before CSRF, and 503 when the user status is unreadable

**Files:**
- Create: `TESTS/Authorization/AccessOrderTests.cs`
- Modify: `API/Authorization/RouteAccess.cs`, `API/Authentication/AccessCookieAuthenticationHandler.cs`, `API/Authentication/CsrfMiddleware.cs`, `API/Program.cs` (the block from `UseRouting` to `UseAuthorization`), `APP/Audit/AuthAudit.cs`
- Modify tests: `TESTS/Auth/AuthAuditTests.cs` (the CSRF assertion), `TESTS/Auth/SessionTests.cs` (`Access_DatabaseUnavailable_Returns503`), `TESTS/Authorization/AuthorizationAuditTests.cs`

**Interfaces:**
- Consumes: from Task 1, the test kit, `POST /test/rbac/users/{userId}`, `ErrorResponses.AuthorizationUnavailable`, `RouteAccess.IsStateChanging`
- Produces:
  - `RouteAccess.RequiresSession(HttpContext context) : bool`
  - `AuthAudit.CsrfRejected(string reason, Guid? userId)`
  - `AuthAudit.DependencyUnavailable(string dependency, string? errorType = null)`

- [ ] **Step 1: Write the failing tests** in `AccessOrderTests.cs`. "Foreign" means the header `Origin: https://evil.example`. Every case in the table is a `POST` to `/test/rbac/users/{id}` and asserts that the call counter did not move.

| Test | Request | Expected |
| --- | --- | --- |
| `NoSession_ForeignOrigin_Returns401` | no cookie, foreign | 401 `invalid_session` |
| `ExpiredToken_ForeignOrigin_Returns401` | token issued 16 minutes ago, foreign | 401 `invalid_session` |
| `UsersDown_ForeignOrigin_Returns503` | `WithUsersDown`, valid token, foreign | 503 `authorization_unavailable` |
| `NoPermission_ForeignOrigin_ReturnsCsrfRejected` | user without grants, foreign | 403 `csrf_rejected` |
| `NoPermission_UnknownId_ReturnsPermissionDenied` | user without grants, no `Origin`, random id | 403 `permission_denied` |

Add two more:

```csharp
[Fact]
public async Task SameToken_RoleRemoved_Then_UserBlocked_Returns403Then401()
// `user` role: POST gives 200. Delete the UserRoles row: 403 permission_denied.
// AuthTestKit.SetStatusAsync(Blocked): 401 invalid_session. One token throughout.

[Fact]
public async Task PublicPost_DamagedCookie_ForeignOrigin_ReturnsCsrfRejected()
// POST /auth/logout with "access_token=garbage" and a foreign origin: 403 csrf_rejected
```

In `AuthorizationAuditTests`:

```csharp
[Fact]
public async Task UsersUnavailable_LogsDependencyAndErrorTypeOnly()
Assert.Contains(logs.Messages, line => line.Contains("EventName=DependencyUnavailable", Ordinal)
    && line.Contains("Category=users ErrorType=TimeoutException", Ordinal));
Assert.DoesNotContain(logs.Messages, line => line.Contains("users down", Ordinal));

[Fact]
public async Task CsrfRejected_OnProtectedRoute_LogsUser()
Assert.Contains(logs.Messages, line => line.Contains($"EventName=CsrfRejected UserId={user.Id}", Ordinal)
    && line.Contains("Category=csrf_rejected Reason=origin", Ordinal));
```

In `AuthAuditTests`, the CSRF assertion becomes `Category=csrf_rejected Reason=origin`. In `SessionTests.Access_DatabaseUnavailable_Returns503`, also assert the code `authorization_unavailable`.

- [ ] **Step 2: Run them**

Run: `test AccessOrderTests`
Expected: FAIL. The first three cases in the table return 403 `csrf_rejected`.

- [ ] **Step 3: Implement**

- `RouteAccess.RequiresSession`: the negation of the condition now at the top of `AccessCookieAuthenticationHandler` (endpoint present, `IAuthorizeData` or `AuthorizationPolicy` metadata, no `IAllowAnonymous`). Use it there instead of the inline condition, and keep both comments.
- `AccessCookieAuthenticationHandler`: wrap only the `IsActiveAsync` call. On any exception except `OperationCanceledException`, set the failure to `users`, remember the exception's type name and return `Fail`. `HandleChallengeAsync` then calls `DependencyUnavailable("users", errorType)` and writes 503 `AuthorizationUnavailable`. Every other failure keeps today's 401 path.
- `CsrfMiddleware`: replace the method list with `RouteAccess.IsStateChanging`. When `RequiresSession` is true and `context.User.Identity?.IsAuthenticated` is not true, call `next`, because authorization will answer 401 or 503. Pass the `sub` claim as `userId`, or null.
- `AuthAudit`: `CsrfRejected` writes `EventName`, `UserId`, `Outcome`, `Category`, `Reason` in this order. `DependencyUnavailable` adds `ErrorType` at the end. The caller in `LoginService` stays as it is.
- `Program.cs`: the order becomes `UseRouting`, `UseCors`, `UseAuthentication`, `CsrfMiddleware`, `UseRateLimiter`, `UseAuthorization`.

- [ ] **Step 4: Run all tests**

Run: `test all`
Expected: PASS, including the unchanged `BrowserProtectionTests` and `RateLimitTests`.

- [ ] **Step 5: Commit** as `feat(authorization): check identity before CSRF and fail closed on user lookup`

---

### Task 3: A route without a valid declaration is closed

**Files:**
- Create: `API/Authorization/RouteDeclarationMiddleware.cs`, `API/Authorization/RouteDeclarationCheck.cs`, `TESTS/Authorization/RouteAccessTests.cs`, `TESTS/Authorization/RouteDeclarationTests.cs`
- Modify: `API/Authorization/RouteAccess.cs`, `API/Authorization/RequirePermissionAttribute.cs`, `API/DependencyInjection.cs`, `API/Program.cs`, `APP/Audit/RbacAudit.cs`
- Modify tests: `TESTS/Rbac/EndpointAccessConventionTests.cs`, `TESTS/Auth/ProtectedTestController.cs`, `TESTS/Auth/SessionTests.cs` (`Access_ValidCookie_PassesOnlyTheUserId`)

**Interfaces:**
- Consumes: `AuthAudit.DependencyUnavailable` (Task 2), `ErrorResponses.AuthorizationUnavailable` (Task 1)
- Produces:
  - `RouteAccess.FindError(Endpoint endpoint) : string?`, null when the declaration is valid
  - `RouteDeclarationMiddleware(RequestDelegate next, AuthAudit audit)`
  - `RouteDeclarationCheck(EndpointDataSource endpoints, RbacAudit audit) : IHealthCheck, IHostedLifecycleService`
  - `RbacAudit.RouteDeclarationInvalid(string? operation, string reason)`, level Error

- [ ] **Step 1: Write the failing unit tests** in `RouteAccessTests.cs`. Build `new Endpoint(null, new EndpointMetadataCollection(metadata), "test")`.

| Metadata | `FindError` |
| --- | --- |
| `AllowAnonymousAttribute` | null |
| `RequirePermission("users", "read")` | null |
| `RequirePermission("USERS", "Read")` | null |
| `RequirePermission("unknown.thing", "read")` (unknown to the policy, §6.2) | null |
| nothing | not null |
| `AuthorizeAttribute` | not null |
| `AllowAnonymousAttribute` and `RequirePermission("users", "read")` | not null |
| `RequirePermission("users", "read")` and `RequirePermission("users", "update")` | not null |
| `RequirePermission(" users", "read")` | not null |
| `RequirePermission("users", "")` | not null |

- [ ] **Step 2: Write the failing integration tests** in `RouteDeclarationTests.cs`

Define `internal sealed class UndeclaredRoutesController : ControllerBase` in this file, with `GET /test/undeclared/none` (no attribute) and `GET /test/undeclared/authorize-only` (`[Authorize]`), both counting calls. It is internal so that MVC does not discover it. Only this class adds it, with `AddControllers().ConfigureApplicationPartManager(...)` and a private `IApplicationFeatureProvider<ControllerFeature>` that appends the type (§11).

```csharp
[Theory]
[InlineData("/test/undeclared/none")]
[InlineData("/test/undeclared/authorize-only")]
public async Task InvalidRoute_Returns503EvenForAdmin_HandlerNotCalled(string path)
await AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "authorization_unavailable");
Assert.Contains(logs.Messages, line => line.Contains("EventName=DependencyUnavailable", Ordinal)
    && line.Contains("Category=route_configuration", Ordinal));

[Fact]
public async Task InvalidRoute_FailsHealth_IsLoggedAtStartup_OtherRoutesWork()
// GET /health: 503 "Unhealthy". GET /admin/rbac/roles as the administrator: 200.
Assert.Equal(2, logs.Messages.Count(line => line.Contains("EventName=RouteDeclarationInvalid", Ordinal)));
Assert.Contains(logs.Messages, line => line.Contains("EventName=RouteDeclarationInvalid", Ordinal)
    && line.Contains("UndeclaredRoutesController", Ordinal));

[Fact]
public async Task UnknownUrl_Returns404_WrongMethod_Returns405()
// plain factory: GET /no-such-route is 404, GET /auth/login is 405
```

- [ ] **Step 3: Update the existing tests**

- `EndpointAccessConventionTests`: keep the filter on the test assembly and assert `RouteAccess.FindError(endpoint)` is null for every remaining endpoint.
- `ProtectedTestController`: replace `[Authorize]` with `[RequirePermission("users", "read")]`.
- `SessionTests.Access_ValidCookie_PassesOnlyTheUserId`: create the user with `RbacTestKit.CreateUserWithRolesAsync(app.Services, RbacCatalog.UserRole)`. The other tests there expect 401 or 503 and stay as they are.

- [ ] **Step 4: Run them**

Run: `test RouteAccessTests`
Expected: the build fails because `FindError` does not exist.

- [ ] **Step 5: Implement**

- `FindError`: collect permissions as the convention test does today, from `IAuthorizationRequirementData` metadata and its `PermissionRequirement`s. Apply §6.2 rules 1 to 4. The receipt rules come in Task 4.
- `RouteDeclarationMiddleware`: act only when `context.GetEndpoint()` is a `RouteEndpoint` whose `FindError` is not null. Call `DependencyUnavailable("route_configuration")` and write 503 `AuthorizationUnavailable`. Comment why it checks for `RouteEndpoint`: a 405 is a generated `Endpoint` without metadata.
- `RouteDeclarationCheck`: `CheckHealthAsync` reads `endpoints.Endpoints` on every call and returns the registration's failure status when any is invalid. `StartedAsync` logs each invalid endpoint's `DisplayName` and reason. The other lifecycle methods return `Task.CompletedTask`. Comment why it is `StartedAsync`: the route list is still empty in `StartAsync`.
- `AddApi`: `AddSingleton<RouteDeclarationCheck>()`, `AddHostedService(sp => sp.GetRequiredService<RouteDeclarationCheck>())` and `.AddCheck<RouteDeclarationCheck>("routes")`.
- `Program.cs`: add `UseMiddleware<RouteDeclarationMiddleware>()` between `UseCors` and `UseAuthentication`.
- `RequirePermissionAttribute`: `AllowMultiple = false`.

- [ ] **Step 6: Run all tests**

Run: `test all`
Expected: PASS. If `PolicyConsistencyTests.Health_IsHealthy_AfterStartup` fails, a test controller has an invalid declaration. Fix that controller, not the check.

- [ ] **Step 7: Commit** as `feat(authorization): close routes without a valid access declaration`

---

### Task 4: Receipts

**Files:**
- Create: `API/Authorization/AcceptReceiptAttribute.cs`, `API/Authorization/ReceiptAuthorizationHandler.cs`, `TESTS/Authorization/ReceiptTestController.cs`, `TESTS/Authorization/ReceiptTests.cs`
- Modify: `API/Authorization/RouteAccess.cs`, `API/DependencyInjection.cs`, `TESTS/Authorization/RouteAccessTests.cs`

**Interfaces:**
- Consumes: `RouteAccess.RequiresSession` (Task 2), `RouteAccess.FindError` (Task 3), `RbacAudit.AccessRejected` (Task 1)
- Produces: `AcceptReceiptAttribute(string headerName)` with `HeaderName`, `ReceiptRequirement`, `ReceiptAuthorizationHandler(RbacAudit audit) : IAuthorizationHandler` and `RouteAccess.HasReceipt(HttpContext context) : bool`, all as in §7.1

- [ ] **Step 1: Write the test controller**: public, with the route `test/receipts/{id}` and a call counter keyed by `id`

- `GET` and `POST` `both`: `[AcceptReceipt("Test-Receipt")]` and `[RequirePermission("users", "delete")]`
- `GET` `only`: `[AcceptReceipt("Test-Receipt")]`

- [ ] **Step 2: Write the failing tests** in `ReceiptTests.cs`. Each also asserts whether the handler ran: once for 200, never otherwise.

| Test | Request | Expected |
| --- | --- | --- |
| `Receipt_NoCookie_Runs` (`both`, `only`) | receipt | 200 |
| `Receipt_DamagedCookie_Runs` (`both`, `only`) | receipt, `access_token=garbage` | 200 |
| `Receipt_UsersDown_Runs` | `both`, receipt, valid token, `WithUsersDown` | 200 |
| `Receipt_ForeignOrigin_ReturnsCsrfRejected` | `POST both`, receipt, foreign origin | 403 `csrf_rejected` |
| `NoReceipt_WithPermission_Runs` | `both`, user with the `user` role | 200 |
| `NoReceipt_WithoutPermission_Returns403` | `both`, user without grants | 403 `permission_denied` |
| `NoReceipt_Guest_Returns401` (`both`, `only`) | nothing | 401 `invalid_session` |
| `BlankReceipt_Guest_Returns401` (`both`, `only`) | `Test-Receipt: " "` | 401 `invalid_session` |
| `ReceiptOnly_NoReceipt_Admin_Returns403` | `only`, administrator | 403 `permission_denied` |
| `ReceiptOnUndeclaredRoute_IsIgnored` | `GET /test/rbac/users/{id}`, receipt, no cookie | 401 `invalid_session` |

Send the blank header with `TryAddWithoutValidation`. `ReceiptOnly_NoReceipt_Admin_Returns403` also asserts a log line with `EventName=AccessRejected ActorUserId={admin.Id}` and `Result=denied Category=permission_denied`. `Receipt_NoCookie_Runs` uses a random receipt value and asserts that no log line contains it.

Add to `RouteAccessTests`:

| Metadata | `FindError` |
| --- | --- |
| `AcceptReceipt("Test-Receipt")` | null |
| `AcceptReceipt("Test-Receipt")` and `RequirePermission("users", "delete")` | null |
| `AcceptReceipt("")` | not null |
| two `AcceptReceipt` attributes | not null |
| `AllowAnonymousAttribute` and `AcceptReceipt("Test-Receipt")` | not null |

- [ ] **Step 3: Run them**

Run: `test Receipt`
Expected: the build fails because `AcceptReceiptAttribute` does not exist.

- [ ] **Step 4: Implement**

- `HasReceipt`: the endpoint's `AcceptReceiptAttribute` exists and the named request header is not empty or whitespace. `RequiresSession` returns false when it is true.
- `FindError`: add the receipt parts of §6.2 rules 1, 2, 3 and 5.
- `ReceiptAuthorizationHandler.HandleAsync`, with `context.Resource as HttpContext`; when the resource is not an `HttpContext`, do nothing:
  - Receipt present: `Succeed` every item of `context.PendingRequirements.ToArray()`. Copy first, because `Succeed` changes the collection.
  - No receipt, and `context.Requirements` has a `PermissionRequirement`: `Succeed` only the `ReceiptRequirement`.
  - No receipt and no permission: do not succeed. If a pending `ReceiptRequirement` exists and the user is authenticated, call `AccessRejected(userId, null, null, operation, null, "denied", "permission_denied")`.
  - Never call `Fail`.
- `AddApi`: `AddSingleton<IAuthorizationHandler, ReceiptAuthorizationHandler>()`.

- [ ] **Step 5: Run all tests**

Run: `test all`
Expected: PASS.

- [ ] **Step 6: Commit** as `feat(authorization): accept a declared receipt instead of a session`

---

### Task 5: Ownership refusal

**Files:**
- Create: `TESTS/Authorization/OwnedTestController.cs`, `TESTS/Authorization/OwnershipTests.cs`
- Modify: `API/Contracts/ErrorResponse.cs`, `APP/Audit/RbacAudit.cs`

**Interfaces:**
- Consumes: the test kit (Task 1)
- Produces: `ErrorResponses.OwnershipDenied` with code `ownership_denied` and message "You do not have access to this resource.", and `RbacAudit.OwnershipDenied(Guid actorUserId, string? operation, Guid resourceId)`

- [ ] **Step 1: Write the reference controller**: `GET /test/owned/{resourceId}` with `[RequirePermission("users", "read")]`. Owners live in a static `ConcurrentDictionary<Guid, Guid>` that tests fill, and lookups are counted per `resourceId`. It follows the order of §7.4.

- [ ] **Step 2: Write the failing tests** in `OwnershipTests.cs`

| Test | Caller | Resource | Expected |
| --- | --- | --- | --- |
| `Owner_Returns200` | `user` role | own | 200 |
| `OtherOwner_Returns403OwnershipDenied` | `user` role | someone else's | 403 `ownership_denied` |
| `MissingResource_Returns404` | `user` role | random id | 404 |
| `NoPermission_RealAndUnknownId_SameResponse` | no grants | someone else's, then random | both 403 `permission_denied` with equal bodies, no lookup |

`OtherOwner_Returns403OwnershipDenied` also asserts one log line that contains `EventName=OwnershipDenied ActorUserId={user.Id}`, `ResourceId={resourceId}` and `Category=ownership_denied`.

- [ ] **Step 3: Run them**

Run: `test OwnershipTests`
Expected: the build fails because `OwnershipDenied` does not exist.

- [ ] **Step 4: Implement** the two members in Interfaces. The log level is Information, like `AccessRejected`.

- [ ] **Step 5: Run all tests**

Run: `test all`
Expected: PASS.

- [ ] **Step 6: Commit** as `feat(authorization): add the ownership refusal`

---

### Task 6: 401 causes, documentation and final check

**Files:**
- Modify: `TESTS/Authorization/AuthorizationAuditTests.cs`, `docs/openapi.yaml`, `README.md:164`, `CLAUDE.md`

**Interfaces:**
- Consumes: everything above. Produces no production code.

- [ ] **Step 1: Write the 401 coverage test**

```csharp
[Theory] // missing, malformed, signature, expired, claims, token_use, user_inactive
public async Task Unauthenticated_Returns401_LogsCategory_NoRbac_NoHandler(string category)
await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "invalid_session");
Assert.Contains(logs.Messages, line => line.Contains($"Auth audit EventName=AccessRejected Outcome=failure Category={category}", Ordinal));
Assert.DoesNotContain(logs.Messages, line => line.Contains($"RBAC audit EventName=AccessRejected ActorUserId={user.Id}", Ordinal));
Assert.Equal(0, RbacProtectedTestController.CallsFor(user.Id));
// when a cookie was sent: no log line contains its value
```

Use a user without grants, so that a wrong call to RBAC would leave an audit line. The cookie for each category:

| Category | Cookie |
| --- | --- |
| `missing` | none |
| `malformed` | `garbage` |
| `signature` | a valid token with the signature part of another user's token |
| `expired` | issued 16 minutes ago |
| `claims` | signed with the access key, another `aud` |
| `token_use` | signed with the access key, `token_use=refresh` |
| `user_inactive` | a valid token of a `Blocked` user |

Build the `claims` and `token_use` tokens with `JsonWebTokenHandler` and the app's `IOptions<JwtOptions>`.

Run: `test AuthorizationAuditTests`
Expected: PASS at once, because this behavior exists. A failure is a real defect: fix the code, not the test.

- [ ] **Step 2: Update `docs/openapi.yaml`**

- `ErrorResponse.code` enum: `forbidden` becomes `permission_denied`; add `authorization_unavailable`.
- `responses.Forbidden`: description, example name and example code become `permission_denied`.
- Add `responses.AuthorizationUnavailable` with two examples: `authorization_unavailable` (the user status or the policy cannot be read) and `service_unavailable` (the database failed inside the operation). Every `/admin/rbac/*` **503** refers to it. The other operations keep `ServiceUnavailable`.
- `/health`: the summary, the description and both response descriptions also name the route declarations.
- Do not add `ownership_denied`, because no documented operation returns it.

Run: `npx --yes @redocly/cli@latest lint docs/openapi.yaml --extends=minimal` before and after the change.
Expected: no new error.

- [ ] **Step 3: Update `README.md:164` and `CLAUDE.md`**

- README: `/health` also needs every route to have a valid access declaration.
- `CLAUDE.md`, Architecture: extend the `Authorization/` list with `[AcceptReceipt]`, `RouteAccess`, the route declaration middleware and its `routes` health check. Add `Authorization/` to the list of test folders. Add one sentence: every endpoint needs `[AllowAnonymous]`, one `[RequirePermission]` or `[AcceptReceipt]`, or it answers 503.

- [ ] **Step 4: Final check**

| Command | Expected |
| --- | --- |
| `dotnet build FEDept.BackendCourse.GroupA1.Api.Template.sln` | no errors, no new warnings |
| `test all` with `--collect:"XPlat Code Coverage"` | PASS; `line-rate` in `coverage.cobertura.xml` is at least 0.80 with `**/Migrations/*.cs` excluded |
| `dotnet format FEDept.BackendCourse.GroupA1.Api.Template.sln --verify-no-changes` | exit code 0 |
| `dotnet ef migrations has-pending-model-changes --project src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure --startup-project src/FEDept.BackendCourse.GroupA1.Api.Template` | no changes |
| `grep -rn '"forbidden"' src tests --include=*.cs` | no match |

If coverage is below 80%, report the number and the least covered files. Do not add unrelated tests without asking.

- [ ] **Step 5: Commit** as `docs(authorization): document the access chain and cover every 401 cause`

---

## Acceptance map

| Spec criterion | Proved in |
| --- | --- |
| AC-1, AC-2, AC-3, AC-4 | Task 3 (receipt rules of AC-3: Task 4) |
| AC-5, AC-7 | Task 2 |
| AC-6 | Task 6 |
| AC-8 | Task 1 (policy), Task 2 (users) |
| AC-9 | Task 4 |
| AC-10 | Task 5 |
| AC-11 | Task 2 and the existing `BrowserProtectionTests` and `SessionTests` |
| AC-12 | Task 1 |
| AC-13 | Tasks 1, 2, 4 and 6 |
| AC-14 | Task 6 |
