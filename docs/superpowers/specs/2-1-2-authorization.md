# 2.1.2 Authorization: one access chain for every protected operation (spec)

Plan: [../plans/2-1-2-authorization.md](../plans/2-1-2-authorization.md)

Status: approved on 2026-12-16. Branch: `feat/2-1-3-rbac`.

## 1. Overview

**Goal.** Every protected operation goes through one chain, always in the same order: route declaration, access token, current user status, CSRF for a change, RBAC, then the handler. The response tells the client what went wrong: **401** means the identity is not established, **403** means a known user is refused, and **503** means a safe decision is impossible. An error or a forgotten declaration never opens a route.

**Why.** This is course assignment 2.1.2. Most of it already works because the RBAC task (2.1.3) built the permission check on this branch. This task closes the gaps between that code and the 2.1.2 contract. Modules 2.1.4, 3.1.x and 5.x then add their operations on top without touching the chain.

**Size.** A small project: about 5 new source files, about 12 changed ones, and tests. There is no schema change and no migration.

**In scope**

- A declaration check for every route: at startup, in `/health`, and on each request.
- The receipt declaration: a route may name a header that replaces the session.
- CSRF after the identity is established on protected routes.
- The codes `permission_denied`, `ownership_denied` and `authorization_unavailable`.
- **503** `authorization_unavailable` when the user's status cannot be read.
- The audit categories of section 1.5 of the source.
- `docs/openapi.yaml`, `README.md`, `CLAUDE.md` and tests.

**Out of scope**

- The client's single-flight refresh and its logs (1.3.3 and the last audit item in 1.5). This repository has no frontend, and the RBAC page says a separate one is not required. The server side of that contract is in scope: **401** is always produced before the handler, so one repeat is safe.
- Real operations that use receipts or ownership: deletion status (3.1.6), profiles (2.1.4), history (5.2.3). Test-only routes prove both mechanisms here.
- Checking the value of a receipt. That belongs to the handler of the operation.
- Issuing, refreshing and clearing tokens. The authentication module already does this.
- Splitting `/health` into liveness and readiness (see D-7).

**Must not happen**

- A route without a declaration runs its handler.
- A dependency failure looks like **401** or **403**.
- An unknown URL or a wrong HTTP method starts to return **503** instead of **404** or **405**.
- Login, refresh, logout, registration or `/health` starts to depend on a cookie or on the user's status.

## 2. Source

- [2.1.2 Authorization](https://github.com/pavel-skripko-innowise/inno-fe-be-a1/blob/main/courses-content/backend/A/1/en/2.1.2%20%D0%90%D0%B2%D1%82%D0%BE%D1%80%D0%B8%D0%B7%D0%B0%D1%86%D0%B8%D1%8F.md), section "Practical assignment" (1.1-1.6). The "Theory" section was used to clarify terms.
- [2.1.3 RBAC](https://github.com/pavel-skripko-innowise/inno-fe-be-a1/blob/main/courses-content/backend/A/1/en/2.1.3%20RBAC.md), checked for conflicts. It asks only for "the standard error" on **403**, so the new codes do not contradict it. It does not mention receipts.
- 3.1.6, only the part that describes how `Deletion-Receipt` is declared.
- Project rules: `CLAUDE.md`, `.claude/rules/*`, and the existing [RBAC spec](2-1-3-rbac-roles-and-permissions.md).

## 3. What exists and what is missing

| Requirement | Today | Change |
| --- | --- | --- |
| Token only from the `access_token` cookie; HS256, `iss`, `aud`, `iat`, `exp`, `sub`, `token_use` | Done in `JwtTokenService` and `AccessCookieAuthenticationHandler` | None |
| User status read on every request | Done through `IUserRepository.IsActiveAsync` | None |
| Public routes ignore a damaged cookie | Done | None |
| RBAC version check, atomic reload, no stale snapshot | Done in `RbacAuthorizer` and `RbacPolicyCache` | None |
| JWT keys required at startup | Done, the app does not start without them | None |
| A route without a declaration is closed | **Open.** Only `EndpointAccessConventionTests` notices it. A bare `[Authorize]` lets in any signed-in user | Declaration check |
| CSRF after the identity | CSRF runs before authentication, so a missing session can give **403** | Reorder |
| `permission_denied`, `authorization_unavailable` | `forbidden`, `service_unavailable` | Rename |
| User database down gives **503** `authorization_unavailable` | The exception reaches `DependencyFailureHandler`, which returns `service_unavailable` | Handle in the authentication handler |
| Receipt, `ownership_denied` | Missing | Add |
| Audit: policy version, dependency category, critical admissions, bad routes | Missing | Add |

## 4. Approaches

- **A. Keep the ASP.NET Core chain and fix it. Chosen.** One small middleware checks declarations, CSRF moves after authentication, and the RBAC handler stays. The diff is small and the existing tests keep guarding it. The trade-off is that the chain is spread over several classes, so tests must pin the order.
- **B. One own guard middleware** that replaces `UseAuthentication` and `UseAuthorization`. The order would be readable in one file and the receipt would be a plain `if`. It would discard tested code and replace framework security code with our own.

A was chosen because the source's .NET note describes "one middleware chain and policy-based authorization", which the project already has. "In one place" in the source means centrally, not in one file.

`AuthorizationOptions.FallbackPolicy` was not considered again. The RBAC spec (DP-2) rejected it because unknown URLs would return **401** instead of **404**.

## 5. The chain

```text
UseRouting
UseCors                      a preflight for an allowed origin ends here
RouteDeclarationMiddleware   no valid declaration        -> 503 authorization_unavailable
UseAuthentication            protected routes only: token, then user status
CsrfMiddleware               state-changing methods only -> 403 csrf_rejected
                             protected route without an established user: steps aside
UseRateLimiter               unchanged                   -> 429
UseAuthorization             no identity                 -> 401 invalid_session
                             user status unreadable      -> 503 authorization_unavailable
                             policy unreadable           -> 503 authorization_unavailable
                             no permission               -> 403 permission_denied
handler                      resource lookup 404, ownership 403 ownership_denied, business result
```

Everything before `UseRouting` in `Program.cs` stays as it is.

Authentication only records why it failed. The **401** or **503** is written later, by the challenge in `UseAuthorization`. That is why CSRF must step aside on a protected route that has no established user.

The rate limiter stays after CSRF, as today, so a rejected cross-origin request does not use up a permit. Every rate-limited route is public, so moving authentication before the limiter adds no database read to them.

Which problem wins when a request has several:

| Request to a protected `POST` | Response |
| --- | --- |
| No session and a bad `Origin` | **401** `invalid_session` |
| User database down and a bad `Origin` | **503** `authorization_unavailable` |
| Valid session, bad `Origin`, no permission | **403** `csrf_rejected` |
| Valid session, good `Origin`, no permission, unknown id | **403** `permission_denied` |

## 6. Route declarations

### 6.1 Kinds

| Kind | Declaration | Behavior |
| --- | --- | --- |
| Public | `[AllowAnonymous]` or `.AllowAnonymous()` | No token, no status, no RBAC |
| Protected | exactly one `[RequirePermission(permission, action)]` | The full chain |
| Receipt and permission | `[AcceptReceipt(header)]` and one `[RequirePermission]` | Header present: no token, no status, no RBAC; the handler checks the receipt. Header absent: the full chain |
| Receipt only | `[AcceptReceipt(header)]` | Header present: the handler runs. Header absent: the handler never runs. Without a session the response is **401** `invalid_session`, and for a signed-in user **403** `permission_denied` |

A receipt header counts as present when its value is not empty or whitespace. When a receipt is present, the access cookie is not read even if it was sent. CSRF still applies to a state-changing method.

### 6.2 What makes a declaration invalid

1. There is no public mark, no permission and no receipt. A bare `[Authorize]` falls here too.
2. A public mark stands beside a permission, a receipt or a bare `[Authorize]`. ASP.NET Core lets `[AllowAnonymous]` win, so without this rule a class-level `[AllowAnonymous]` would silently open a method that declares a permission.
3. There is more than one permission, including one on the class and one on the method, or more than one receipt.
4. The permission or the action breaks the RBAC name format. The check is `RbacNames.TryNormalize`, and the normalized value must equal the lowercased value in `PermissionRequirement`.
5. The receipt header name is empty.
6. An `[Authorize]` with `Roles` or a named `Policy` stands beside a permission or a receipt. It would refuse the request after the permission was already logged as allowed.

A well-formed permission that the current policy does not know is **valid**. It gives **403** `permission_denied`, and starts to work once an administrator adds the grant.

### 6.3 Where it is checked

- **On startup.** After the server has started, every invalid route is logged once, with its name and the reason.
- **In `/health`.** A check named `routes` reports `Unhealthy` while any route is invalid.
- **On each request.** `RouteDeclarationMiddleware` returns **503** for an invalid route. Other routes keep working.

Two framework facts the implementation must respect. Both were checked in the ASP.NET Core 10 source:

- **405 responses are endpoints with empty metadata.** Routing answers a wrong method with a generated `Endpoint` that has no metadata. It is not a `RouteEndpoint`. The middleware checks only `RouteEndpoint`, otherwise every **405** would become **503**.
- **The route list is empty in `IHostedService.StartAsync`.** Routes are connected when the web server starts, which is after the application's hosted services. The startup log therefore uses `IHostedLifecycleService.StartedAsync`. The server may accept a request just before the log line, which is safe because the middleware already refuses invalid routes.

## 7. Contracts

### 7.1 API project: `Authorization/`

```csharp
// (new) an AuthorizeAttribute, so a request without a receipt and a session gets the 401 challenge.
// The requirement stops a signed-in user: [Authorize] alone would let any of them in.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AcceptReceiptAttribute(string headerName) : AuthorizeAttribute, IAuthorizationRequirementData
{
    public string HeaderName { get; } = headerName;
    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new ReceiptRequirement()];
}

// (new, same file)
public sealed class ReceiptRequirement : IAuthorizationRequirement;

// (new) the only code that interprets declarations
public static class RouteAccess
{
    // null when the declaration is valid, else a short reason for the log (6.2)
    public static string? FindError(Endpoint endpoint);

    // true when the endpoint declares a receipt and the request carries that header
    public static bool HasReceipt(HttpContext context);

    // true when the request must prove a session: the endpoint asks for authorization,
    // is not public, and no receipt is present
    public static bool RequiresSession(HttpContext context);

    // false for GET, HEAD, OPTIONS and TRACE; shared by CsrfMiddleware and the critical-operation log
    public static bool IsStateChanging(HttpRequest request);
}

// (new) 503 for a RouteEndpoint with an invalid declaration
public sealed class RouteDeclarationMiddleware(RequestDelegate next, AuthAudit audit);

// (new) health check "routes" and the startup log; both read the injected EndpointDataSource
public sealed class RouteDeclarationCheck(EndpointDataSource endpoints, RbacAudit audit)
    : IHealthCheck, IHostedLifecycleService;

// (new) receipt present: marks every pending requirement as met.
// Receipt absent, route also has a permission: marks only ReceiptRequirement as met; the permission decides.
// Receipt absent, receipt-only route: leaves it unmet, and logs the refusal when the user is signed in.
public sealed class ReceiptAuthorizationHandler(RbacAudit audit) : IAuthorizationHandler;
```

- `RouteDeclarationCheck` is registered once as a singleton and forwarded to both roles.
- An unmet `ReceiptRequirement` needs no code of its own in `RbacAuthorizationResultHandler`. ASP.NET Core challenges a guest (**401**) and forbids a signed-in user (**403**).
- `ReceiptAuthorizationHandler` is a stateless singleton. It is safe beside `PermissionAuthorizationHandler`, which returns without a decision when there is no authenticated user, so nothing calls `Fail`.
- `RouteAccess.RequiresSession` replaces the condition at the top of `AccessCookieAuthenticationHandler` and is also used by `CsrfMiddleware`. It keeps accepting `AuthorizationPolicy` metadata, which an existing test covers.
- `RequirePermissionAttribute` changes to `AllowMultiple = false`, so two permissions on one method do not compile.

### 7.2 API project: changed classes

- **`AccessCookieAuthenticationHandler`.** It wraps `IsActiveAsync` in a `catch` for every exception except cancellation, as `RbacAuthorizer` does. The failure category becomes `users`. The challenge then writes **503** `authorization_unavailable` instead of **401**.
- **`CsrfMiddleware`.** When `RequiresSession` is true and the user is not authenticated, it calls `next`. Otherwise its rules are unchanged.
- **`PermissionAuthorizationHandler`.** It reads the new `AccessDecision` and writes the audit lines of section 8.
- **`RbacAuthorizationResultHandler`.** It writes the new codes.
- **`ErrorResponses`:**

| Field | Code | Status | Message |
| --- | --- | --- | --- |
| `PermissionDenied` (was `Forbidden`) | `permission_denied` (was `forbidden`) | 403 | unchanged |
| `OwnershipDenied` (new) | `ownership_denied` | 403 | "You do not have access to this resource." |
| `AuthorizationUnavailable` (new) | `authorization_unavailable` | 503 | "Access cannot be checked right now. Try again later." |

`service_unavailable` stays for failures inside a handler, such as a database outage after admission. Authorization responses contain no token, user id, status, role, permission or policy version.

### 7.3 Application project

`AccessDecision` changes from an enum to a union, in the same style as `TokenValidation`:

```csharp
public abstract record AccessDecision
{
    public sealed record Allowed(long PolicyVersion) : AccessDecision;
    public sealed record Denied(long PolicyVersion) : AccessDecision;
    // Dependency is "rbac_version" or "rbac_snapshot"; PolicyVersion is null when it could not be read
    public sealed record Unavailable(string Dependency, long? PolicyVersion) : AccessDecision;
}
```

`IRbacAuthorizer.AuthorizeAsync` keeps its signature. A failed version read gives `rbac_version`. A failed snapshot load or a failed read of the user's roles gives `rbac_snapshot`, because the source counts assignments as part of the snapshot.

### 7.4 Ownership rule for handlers

A handler that has an owner rule works in this order: load the resource, **404** when it is missing, compare the owner with `sub`, then call `RbacAudit.OwnershipDenied` and return **403** `ErrorResponses.OwnershipDenied` on a mismatch. There is no shared helper, because no production operation uses the rule yet. `OwnedTestController` in the tests is the reference.

## 8. Audit

Request ids come from the logging scope, as today. No line contains a token, a cookie, a header value, a receipt, a body or a list of roles.

| Event | Method | Fields |
| --- | --- | --- |
| 401 | `AuthAudit.AccessRejected` (unchanged) | `Category`: `missing`, `malformed`, `signature`, `expired`, `claims`, `token_use`, `user_inactive` |
| 403 CSRF | `AuthAudit.CsrfRejected(reason, userId)` | `Category=csrf_rejected`, `Reason`: `origin` or `header`, `UserId` (null on a public route) |
| 403 permission | `RbacAudit.AccessRejected` | existing fields, plus `PolicyVersion` and `Category=permission_denied`; `Result=denied`. On a receipt-only route `Permission`, `Action` and `PolicyVersion` are null |
| 403 ownership | `RbacAudit.OwnershipDenied` (new) | `ActorUserId`, `Operation`, `ResourceId`, `Category=ownership_denied` |
| 503 policy | `RbacAudit.AccessRejected` | `PolicyVersion`, `Category`: `rbac_version` or `rbac_snapshot`; `Result=unavailable` |
| 503 user status | `AuthAudit.DependencyUnavailable("users", errorType)` | `Category=users`, `ErrorType` (a new optional field: the exception's type name, never its message) |
| 503 bad route | `AuthAudit.DependencyUnavailable("route_configuration")` | `Category=route_configuration` |
| Admission to a critical operation | `RbacAudit.AccessAllowed` (new) | `ActorUserId`, `Permission`, `Action`, `Operation`, `PolicyVersion`, `Result=allowed` |
| Bad route found at startup | `RbacAudit.RouteDeclarationInvalid` (new), level Error | `Operation`, `Reason` |

A **critical operation** is a protected route called with a state-changing method (anything except GET, HEAD, OPTIONS and TRACE).

The existing `CsrfRejected` line changes: today `Category` holds `origin` or `header`. That value moves to `Reason`, so `Category` matches the source.

## 9. Decisions made while writing

You picked approach A. Three scope calls were proposed in the conversation: the receipt is built in this task, ownership is proved through a test-only route, and the client part is left out. They and the calls below were approved with this document:

- **D-1.** A receipt-only route without its header returns **401** to a guest and **403** `permission_denied` to a signed-in user. The practical part of the source does not say. Returning **401** to a signed-in user would make the client refresh, fail again and sign the user out (1.3.3). No planned operation is receipt-only: 3.1.6 has a permission beside its receipt.
- **D-2.** An empty receipt header counts as absent.
- **D-3.** CSRF also applies when a receipt is present. It is the existing rule, and keeping it avoids a special case.
- **D-4.** "Critical operation" means a state-changing method. The source does not define it. This needs no extra mark on routes.
- **D-5.** A failed read of the user's roles is logged as `rbac_snapshot`.
- **D-6.** An invalid route makes `/health` fail, but the other routes keep working.
- **D-7.** `/health` stays one endpoint. The source allows a separate internal readiness endpoint but does not require it.
- **D-8.** The code change from `forbidden` to `permission_denied` breaks clients that read the old code. RBAC is not merged to `main` yet, so nobody should depend on it.

**Left to the builder:** private helpers, the exact wording of log reasons, and how tests register an invalid route (see the note in section 11).

## 10. Files

```text
src/FEDept.BackendCourse.GroupA1.Api.Template.Application/
  Models/AccessDecision.cs                          (mod) union with version and dependency
  Services/RbacAuthorizer.cs                        (mod) says what was unavailable
  Audit/AuthAudit.cs                                (mod) CsrfRejected, DependencyUnavailable
  Audit/RbacAudit.cs                                (mod) AccessRejected, AccessAllowed, OwnershipDenied, RouteDeclarationInvalid

src/FEDept.BackendCourse.GroupA1.Api.Template/
  Authorization/AcceptReceiptAttribute.cs           (new)
  Authorization/RouteAccess.cs                      (new)
  Authorization/RouteDeclarationMiddleware.cs       (new)
  Authorization/RouteDeclarationCheck.cs            (new)
  Authorization/ReceiptAuthorizationHandler.cs      (new)
  Authorization/RequirePermissionAttribute.cs       (mod) AllowMultiple = false
  Authorization/PermissionAuthorizationHandler.cs   (mod)
  Authorization/RbacAuthorizationResultHandler.cs   (mod)
  Authentication/AccessCookieAuthenticationHandler.cs (mod)
  Authentication/CsrfMiddleware.cs                  (mod)
  Contracts/ErrorResponse.cs                        (mod)
  DependencyInjection.cs                            (mod) handler, check, hosted service
  Program.cs                                        (mod) middleware order

tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/
  Authorization/AuthorizationTestKit.cs             (new) outage stubs, log capture, error assertion
  Authorization/RouteAccessTests.cs                 (new) unit: every rule in 6.2
  Authorization/RouteDeclarationTests.cs            (new) 503, /health, startup log, 404 and 405
  Authorization/AccessOrderTests.cs                 (new) the table in section 5, outages, role change, block
  Authorization/ReceiptTests.cs                     (new)
  Authorization/ReceiptTestController.cs            (new) test-only
  Authorization/OwnershipTests.cs                   (new)
  Authorization/OwnedTestController.cs              (new) test-only, reference for 7.4
  Authorization/AuthorizationAuditTests.cs          (new) section 8
  Auth/ProtectedTestController.cs                   (mod) [RequirePermission("users", "read")]
  Auth/SessionTests.cs                              (mod) the success case needs a user with the `user` role
  Auth/AuthAuditTests.cs                            (mod) CSRF category
  Rbac/RbacProtectedTestController.cs               (mod) a protected POST
  Rbac/AccessCheckTests.cs, Rbac/RoleAdminTests.cs  (mod) permission_denied
  Rbac/PermissionAdminTests.cs, Rbac/RbacStartupServiceTests.cs (mod) new AccessDecision shape
  Rbac/EndpointAccessConventionTests.cs             (mod) uses RouteAccess.FindError

docs/openapi.yaml                                   (mod)
README.md                                           (mod) what makes /health fail
CLAUDE.md                                           (mod) Architecture: Authorization/ and the test folder
```

**OpenAPI.** Rename `forbidden` to `permission_denied`. Add `authorization_unavailable` to the `ErrorResponse` codes and to the **503** response of `/admin/rbac/*`. Describe the new reason for `/health` to fail. `ownership_denied` is not added, because no documented operation returns it yet. `accessCookie` already appears only on protected operations.

## 11. Tests

The tests use the existing in-memory API with a Testcontainers PostgreSQL.

- **Outages.** Replace one repository in DI with a stub that throws: `IUserRepository` for `users`, `IRbacPolicyRepository.GetVersionAsync` for `rbac_version`, `LoadSnapshotAsync` for `rbac_snapshot`. This separates the three cases, which a dead connection string cannot do.
- **Invalid routes.** They must not be ordinary public controllers in the test assembly. Several test classes load that whole assembly, and `PolicyConsistencyTests` expects `/health` to pass there. Use a non-public controller that only the declaration tests add, through their own `IApplicationFeatureProvider<ControllerFeature>`.
- **Handler not called.** Use a call counter keyed by a request id, as `RbacProtectedTestController` does.

## 12. Acceptance criteria

| Id | Criterion | Source |
| --- | --- | --- |
| AC-1 | A route with no declaration, or with only `[Authorize]`, returns **503** `authorization_unavailable` even for an administrator, and its handler does not run | 1.3.2 |
| AC-2 | While an invalid route exists, `/health` returns **503**, the startup log names the route, and valid routes still work | 1.3.2, 1.5 |
| AC-3 | Each rule in 6.2 is detected, including `[AllowAnonymous]` on the class with a permission on the method | 1.3.2 |
| AC-4 | An unknown URL still returns **404**, and a wrong method on a known URL still returns **405** | derived |
| AC-5 | Every row of the table in section 5 holds | 1.3.1, 1.6 |
| AC-6 | Each **401** cause in section 8 returns `invalid_session` and logs its category, and neither RBAC nor the handler runs | 1.3.1, 1.4, 1.5 |
| AC-7 | Blocking a user, or removing the role, refuses the next request with the same token: **401** and **403** | 1.2, 1.6 |
| AC-8 | Failures of the user status, the policy version and the snapshot each return **503** `authorization_unavailable` with their own category, and the handler does not run | 1.3.6, 1.5 |
| AC-9 | With the receipt header, the handler runs without a cookie, with a damaged cookie, and while the user database is down. Without it, the permission applies. On a receipt-only route a guest gets **401** and a signed-in user, even an administrator, **403**, and the handler does not run | 1.3.2 |
| AC-10 | On an owned resource: no permission gives **403** `permission_denied` for a real and a made-up id; with the permission, a missing id gives **404**, another owner **403** `ownership_denied`, and the owner **200** | 1.3.4, 1.6 |
| AC-11 | Public routes work with a damaged access cookie, and cross-origin checks on them behave as before | 1.2, 1.3.5 |
| AC-12 | A permission decision logs the actor, operation, permission, action, version and result. An allowed state-changing request is logged, and an allowed GET is not | 1.5 |
| AC-13 | No log line or authorization response contains a token, a cookie, a receipt or a list of roles | 1.3.1, 1.5 |
| AC-14 | `dotnet test` and `dotnet format --verify-no-changes` pass, `has-pending-model-changes` reports none, and line coverage is at least 80% | 1.6, `CLAUDE.md` |

## 13. Risks

- **The receipt skips the login check.** Nothing but tests uses it until 3.1.6. `RouteAccess.HasReceipt` is the only place that decides it, and AC-9 covers both directions.
- **The order can drift** when someone edits `Program.cs`. `AccessOrderTests` fails if it does.
- **Receipts from another origin.** CORS allows only `Content-Type` and `X-CSRF-Protection`. Task 3.1.6 must add its header there if the frontend has its own origin.
