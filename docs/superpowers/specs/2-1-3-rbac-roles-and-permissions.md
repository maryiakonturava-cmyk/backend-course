# 2.1.3 RBAC: roles and permissions (spec)

Plan: [../plans/2-1-3-rbac-roles-and-permissions.md](../plans/2-1-3-rbac-roles-and-permissions.md)

## 1. Overview

**Goal.** An authenticated user reaches a protected operation only when at least one of the user's roles grants the `permission@action` the handler declares. An RBAC administrator (a holder of `rbac@manage`) manages roles, permissions, grants and user roles through `/admin/rbac/*`. Changes apply on the next request, with no restart and no new sign-in. A missing rule means deny, and an unavailable policy means **503**.

**In scope**

- The access check: a `[RequirePermission(permission, action)]` attribute, its authorization handler, the in-memory policy snapshot with its version, and the 401/403/503 outcomes.
- Admin API for roles, permissions, grants and user roles (sections 1.3.2-1.3.5 of the source).
- The one-time bootstrap from `RBAC_BOOTSTRAP_ADMIN_USER_ID`.
- The `user` role assigned when registration makes a user `active`.
- Policy consistency: the version, the atomic snapshot swap, readiness, and the "someone keeps `rbac@manage`" rule.
- Audit events, OpenAPI, CORS methods for the new verbs, the health check, and tests.

**Out of scope** (the user confirmed this on 2026-12-14)

- Business endpoints that would use RBAC: own profile (`users@read`), user list (`users@list`), update (`users@update`), delete (`users@delete`). The page names these as examples owned by other modules. This task proves the check with a test-only controller.
- The ownership check that adds `*_any` for someone else's record, field filtering, and the data changes of those handlers.
- Issuing tokens, sessions and passwords. These stay with the existing authentication module.
- Direct "user-permission" grants. The source forbids them.

## 2. Source

- URL: <https://github.com/pavel-skripko-innowise/inno-fe-be-a1/blob/main/courses-content/backend/A/1/en/2.1.3%20RBAC.md>, read in full from the raw file.
- Task used: section **"Practical assignment"** (1.1-1.6). The "Theory" section of the same page was used only to clarify the meaning of terms (table layout, normal forms, common failures, the snapshot state diagram).
- Project rules: `CLAUDE.md`, `.claude/rules/architecture.md`, `.claude/rules/dependency-injection.md`, `.claude/rules/workflow.md`.

## 3. Requirements

### Functional

| Id | Requirement | Source |
| --- | --- | --- |
| FR-1 | The access check takes `userId` only from the authenticated context (the `sub` claim set by `AccessCookieAuthenticationHandler`). It does not take it from the body, the query or headers. The handler declares `permission` and `action` on the server, and both are lowercased. | 1.1, 1.3.1 table |
| FR-2 | Access is allowed when at least one of the user's roles has a grant for the permission that has the all-actions flag or contains the action, and the action exists for that permission. Everything else is denied: no roles, no grant, an unknown permission or action. | 1.2 (1, 2), 1.3.1 steps 4-6 |
| FR-3 | A request without an active session gets **401** from authentication, and RBAC is not called. | 1.3.1 step 1, 1.4 |
| FR-4 | A denied request gets **403** with the standard `ErrorResponse`. The handler does not run and the target resource is not read, so an unknown id gives **403**, not **404**. The body lists no roles or permissions and does not say whether the resource exists. | 1.3.1 step 7, responses, 1.4 |
| FR-5 | When the current policy cannot be confirmed or loaded, a protected request gets **503**. The handler does not run, and the old snapshot is not used. | 1.3.1 responses, 1.3.6 step 6, 1.4 |
| FR-6 | Before each check, the snapshot version is compared with `RbacPolicyStates.Version`. When they differ, a new snapshot is loaded in full, its relationships are checked, and it replaces the old one atomically. | 1.3.1 steps 2-3, 1.3.6 steps 3-4 |
| FR-7 | The policy loads at startup, and `/health` fails until a load succeeds. While `RBAC_BOOTSTRAP_ADMIN_USER_ID` is set and the configuration is still empty (bootstrap skipped or failed), `/health` fails too; a restart retries bootstrap. | 1.2 (3), 1.3.6 step 1 |
| FR-8 | Roles: `GET`, `POST /admin/rbac/roles`; `PUT`, `DELETE /admin/rbac/roles/{roleId}`, with the name and description rules, the representation, and delete only when unused. | 1.3.2 |
| FR-9 | Permissions: `GET`, `POST /admin/rbac/permissions`; `PUT`, `DELETE /admin/rbac/permissions/{permissionId}`, with 1-64 unique actions, **409** when removing an action used by an explicit grant, all-actions grants following the action set, and delete only when no grant uses the permission. | 1.3.3 |
| FR-10 | Grants: `GET`, `POST /admin/rbac/grants`; `PUT`, `DELETE /admin/rbac/grants/{grantId}`. One grant per role+permission pair. Missing or empty `actions` means all actions. The API returns `allActions` and `actions` explicitly. | 1.3.4 |
| FR-11 | User roles: `GET` and `PUT /admin/rbac/users/{userId}/roles`. `roleIds` must exist and must not repeat. An empty list removes every role. `PUT` needs an `active` user; any other status gives **409** `user_not_active`, because activation would add `user` to roles set before it (FR-16). | 1.3.5 |
| FR-12 | Each admin change and `Version + 1` are written in one transaction. A rollback leaves the previous data and version. | 1.3.2 step 3, 1.3.3 step 5, 1.3.4 step 4, 1.3.5 step 3, 1.3.6 steps 2, 5 |
| FR-13 | A change after which no user holds `rbac@manage` is rejected with **409**. | 1.1, 1.3.3 step 4, 1.3.4 step 5, 1.3.5 step 4, 1.4 |
| FR-14 | Every admin operation requires `rbac@manage`. **404** is returned only after that check passes. | 1.1, 1.3.2-1.3.5 step 1, 1.4 |
| FR-15 | Bootstrap runs once, only for an empty configuration. It creates `rbac`[`manage`], `users`[`read`, `read_any`, `update`, `update_any`, `delete`, `delete_any`, `list`], role `user` with `users@read`, `users@update` and `users@delete`, and role `admin` with `rbac@manage` and all actions of `users`. It assigns `admin` to the user named by `RBAC_BOOTSTRAP_ADMIN_USER_ID`, and `user` to every existing user who has no roles. A repeated run changes nothing. There is no public endpoint for it. | 1.1 |
| FR-16 | The transaction that makes a user `active` also assigns the `user` role if the link does not exist yet. A `pending` user gets no role. | 1.1, 1.2 (7) |
| FR-17 | After an admin change, the next request uses the new policy without a restart or a new token. | 1.2 (4), 1.3.1, 1.3.6 |
| FR-18 | Admin errors: **400** for an invalid id, name, description or body, an empty action set, a repeated array value, or an action that is not in the permission. **404** for a missing role, permission, grant or user. **409** for a taken name, an existing pair, an entity in use, an action used by a grant, a last-admin violation, or a role change for a user who is not `active`. | 1.4 |
| FR-19 | Audit: role, permission and grant create/replace/delete; user role replacement; rejected admin operations (400/403/404/409/503); access-check denials with `actorUserId`, `permission`, `action` and the operation id; policy version changes; snapshot reload success and failure. An admin event carries `actorUserId`, the operation, the entity type and id, the policy version and the result. | 1.5 |
| FR-20 | RBAC responses contain no JWT, cookies, password, password hash, profile fields or snapshot contents. | 1.3.1-1.3.5 response notes |

### Non-functional

| Id | Requirement | Source |
| --- | --- | --- |
| NFR-1 | The check is applied in one central place. Public endpoints carry an explicit `[AllowAnonymous]`/`.AllowAnonymous()`. Every endpoint is either public or declares a permission. An error or an incomplete configuration denies or returns **503**. It never allows. | 1.6 |
| NFR-2 | Related-table changes and the version are atomic. Indexes cover user roles, grants and unique names. Uniqueness is enforced by database constraints. | 1.6, 1.3.2 |
| NFR-3 | Automated tests cover allow and deny, the union of roles, all actions and individual actions, transaction rollback, snapshot unavailability, and the `user` role on activation. | 1.6 |
| NFR-4 | The project-wide requirements apply: CORS, OpenAPI (`docs/openapi.yaml`), structured logs, health checks, and test line coverage of at least 80%. | 1.6 |
| NFR-5 | Logs contain no JWT, cookies, password, password hash, application secrets, full request headers, `description` values, request bodies or snapshot contents. | 1.5 |
| NFR-6 | The project rules hold. Layering: Application owns the contracts, with no EF types in it. DI: scoped for anything that touches `AppDbContext`, singletons only for state that must be shared, `TimeProvider` for the clock, validated options. Entity mapping uses one `IEntityTypeConfiguration` per entity, a migration covers the schema change, and `has-pending-model-changes` reports no changes. `dotnet format --verify-no-changes` passes. `CLAUDE.md` describes the new folders. | `CLAUDE.md`, `.claude/rules/*` |

### Deliverables

The source asks for working functionality. In this repository that means the code in the three projects, an EF Core migration, the tests, the updated `docs/openapi.yaml`, and an updated `CLAUDE.md` Architecture section. These two files are the planning deliverables.

## 4. Assumptions, decision points and open questions

### Assumptions

- **A-1.** The project's existing EF naming is used: PascalCase tables named after the `DbSet`s (`Roles`, `Permissions`, `PermissionActions`, `Grants`, `GrantActions`, `UserRoles`, `RbacPolicyStates`). The source says "the schema can differ". Columns and relationships follow the source's tables.
- **A-2.** "Empty RBAC configuration" means no row in `Roles` and no row in `Permissions`.
- **A-3.** Bootstrap gives `user` only to existing users with status `Active` and no roles. Pending users get the role later, when they are activated (FR-16: "a `pending` user does not receive a role").
- **A-4.** The bootstrap admin may have any status. The source says only "an existing user".
- **A-5.** "At least one user holds `rbac@manage`" counts any user, whatever their status. User status changes belong to other modules.
- **A-6.** "Operation identifier" in audit lines is the endpoint display name (`HttpContext.GetEndpoint()?.DisplayName`). The request id comes from the existing logging scope.
- **A-7.** Registration with confirmation turned off creates the user directly as `Active`. That is also a move to `active`, so the same transaction assigns `user` (FR-16).
- **A-8.** If the `user` role does not exist (no bootstrap yet, or an admin deleted it), activation assigns nothing and still succeeds.
- **A-9.** Response list order is fixed so clients and tests see stable output. Roles and permissions are sorted by `name`, grants by `createdAt` then `id`, action names and `roleIds` by ordinal value.
- **A-10.** Create endpoints return **201** with the body and no `Location` header, because the source defines no single-item `GET`.

### Decision points (default chosen)

- **DP-1. Where user roles are read.** The snapshot holds the policy (role → permission → allowed actions). A user's role ids are read from `UserRoles` on each check, in the same request that already reads the version. *Default:* live read. User roles are then always current, and the `user` role from registration does not bump the version, so a sign-up does not make every process reload the whole policy. Admin changes to user roles still bump the version (FR-12). *Alternative:* keep user roles in the snapshot and bump the version on every activation.
- **DP-2. Default deny for endpoints without a declaration.** *Default:* a convention test fails when any API endpoint is neither anonymous nor permission-protected (`EndpointAccessConventionTests`), and public endpoints are marked explicitly. *Rejected:* `AuthorizationOptions.FallbackPolicy`. It also applies to requests that match no endpoint, so unknown URLs would return 401/403 instead of 404, and `AccessCookieAuthenticationHandler` deliberately skips authentication for endpoints without authorization metadata.
- **DP-3. Bootstrap without a usable admin id.** When `RBAC_BOOTSTRAP_ADMIN_USER_ID` is not set, or names no user, bootstrap writes nothing and logs a warning. The configuration stays empty, so the next start with a valid id runs it. This is how a fresh database works: register a user, set the variable, restart. A badly formatted value (not a GUID) fails startup through options validation.
- **DP-4. Admin changes are serialized.** Every admin transaction (and bootstrap) first locks the single `RbacPolicyStates` row (`SELECT ... FOR UPDATE`). Policy writes then run one at a time. That makes the last-admin check and `Version + 1` safe under concurrency. Unique constraints still decide name and pair conflicts (NFR-2).
- **DP-5. Response shapes.** Admin endpoints return the Application records `RoleDetails`, `PermissionDetails`, `GrantDetails` and `UserRolesDetails` directly, serialized in camelCase. Separate Api response records would copy them field for field.
- **DP-6. Bootstrap grant for `rbac`.** `admin` gets an explicit grant with the single action `manage`, as the source states, and an all-actions grant for `users`.

### Open questions

- **OQ-1.** The current line coverage of the solution is unknown. If it is already below 80% before this task, AC-20 needs extra tests outside RBAC. This is listed as a risk (R-6) and does not block the design.

## 5. Architecture and data flow

### Components

**Application** (`src/FEDept.BackendCourse.GroupA1.Api.Template.Application/`)

- `Models/Entities/` holds the seven persistence-ignorant RBAC entities.
- `Rbac/`:
  - `RbacNames` normalizes and validates names.
  - `RbacCatalog` holds the constant names: `rbac`, `manage`, `users` and its actions, the `admin` and `user` roles.
  - `RbacPolicyCache` is a singleton that holds the current snapshot and swaps it atomically.
- `Models/`:
  - `RbacPolicySnapshot` is the immutable, joined policy with `Allows`.
  - The rest are result and detail records, `AccessDecision`, `RbacBootstrapResult` and `RbacOptions`.
- `Repositories/` holds the five RBAC repository interfaces.
- `Services/` holds `IRbacAuthorizer`/`RbacAuthorizer` (the check), `IRbacAdminService`/`RbacAdminService` (admin API logic) and `IRbacBootstrapService`/`RbacBootstrapService`.
- `Audit/RbacAudit` writes the structured audit lines.
- `Services/RegistrationService` is changed to assign the `user` role on activation.

**Infrastructure** (`src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure/`)

- `Persistence/EntityTypeConfiguration/Rbac/` holds one configuration per entity.
- `Persistence/AppDbContext.DbSets.cs` gets the seven new `DbSet`s.
- `Migrations/*_Rbac.cs` creates the tables and seeds the `RbacPolicyStates` row.
- `Repositories/` holds the five EF implementations, including the `FOR UPDATE` lock and the repeatable-read snapshot load.

**Api** (`src/FEDept.BackendCourse.GroupA1.Api.Template/`)

- `Authorization/`:
  - `RequirePermissionAttribute` and `PermissionRequirement` declare what an endpoint needs.
  - `PermissionAuthorizationHandler` calls `IRbacAuthorizer`.
  - `RbacAuthorizationResultHandler` writes the 403 or 503 body.
  - `RbacPolicyHealthCheck` reports readiness.
  - `RbacStartupService` runs bootstrap and the first load at startup.
- `Controllers/RbacAdminController` serves `/admin/rbac/*` and carries `[RequirePermission("rbac", "manage")]`.
- `Contracts/` holds the four request records and the new `ErrorResponses` entries.

### Access check flow

```text
request
  -> CsrfMiddleware, RateLimiter (unchanged)
  -> AuthenticationMiddleware: AccessCookieAuthenticationHandler
       (runs because RequirePermissionAttribute is an AuthorizeAttribute; sets "sub" or fails)
  -> AuthorizationMiddleware
       DenyAnonymousAuthorizationRequirement (from [Authorize]) + PermissionRequirement
       PermissionAuthorizationHandler:
         user not authenticated -> return (no RBAC call) -> Challenge -> 401 invalid_session  (FR-3)
         IRbacAuthorizer.AuthorizeAsync(userId, permission, action)
           1. version = IRbacPolicyRepository.GetVersionAsync
           2. snapshot = RbacPolicyCache.GetAsync(version, IRbacPolicyRepository.LoadSnapshotAsync)
                current.Version >= version -> reuse
                else lock, re-check, load in full (repeatable read), validate, swap; failure -> clear, null
           3. roleIds = IUserRoleRepository.GetRoleIdsAsync(userId)
           4. snapshot.Allows(roleIds, permission, action)
           any exception in 1-3 -> Unavailable
         Allowed -> Succeed
         Denied -> RbacAudit.AccessRejected(..., "denied"), Fail(reason "denied")
         Unavailable -> RbacAudit.AccessRejected(..., "unavailable"), Fail(reason "unavailable")
  -> RbacAuthorizationResultHandler
       Forbidden with reason "unavailable" -> 503 service_unavailable
       other Forbidden -> 403 forbidden
       otherwise -> default handler (401 challenge, or the endpoint runs)
  -> controller action (model binding and validation happen only now, so 400/404 come after 401/403)
```

### Admin change flow (`RbacAdminService`)

```text
validate input (400) -> begin transaction -> IRbacPolicyRepository.LockVersionAsync
  -> load targets (404) -> check rules (409 in_use / action_in_use)
  -> apply changes -> IUnitOfWork.SaveChangesAsync (UniqueConstraintViolationException -> 409 name_taken / grant_exists)
  -> IRbacPolicyRepository.AnyUserHasPermissionAsync("rbac", "manage") false -> 409 last_admin
  -> IncrementVersionAsync -> commit -> RbacAudit.AdminOperation(success, version) + PolicyVersionChanged
any rejection after the transaction began -> roll back (dispose without commit) + DiscardChanges -> audit (rejected)
unexpected exception -> audit (failure) -> rethrow (DependencyFailureHandler maps DB outages to 503)
```

The next protected request on any process reads the new version and reloads (FR-17).

### Startup flow

`RbacStartupService.StartAsync` is an `IHostedService`. It runs before the server starts listening and after the Development migrations in `Program.cs`. It creates a scope, calls `IRbacBootstrapService.BootstrapAsync(adminId)`, then `IRbacAuthorizer.IsPolicyAvailableAsync`. It never throws except on cancellation: failures are logged, so the app still starts and `/health` reports `Unhealthy` until a load succeeds and, with the admin id set, until the configuration is no longer empty (FR-7). Bootstrap is not retried in-process: a restart retries it.

### Snapshot states

These match the source's state diagram:

- `Loading` is the first `GetAsync` call.
- `Ready` means `RbacPolicyCache` holds a snapshot.
- `Reloading` means the version changed.
- `Unavailable` means the load failed and the cache is cleared. The next check retries.

## 6. Final file tree

Paths are relative to the repository root. `(new)` = created, `(mod)` = modified.

```text
src/FEDept.BackendCourse.GroupA1.Api.Template.Application/
  Models/Entities/Role.cs                         (new) role entity
  Models/Entities/Permission.cs                   (new) permission entity with Actions
  Models/Entities/PermissionAction.cs             (new) action of a permission
  Models/Entities/Grant.cs                        (new) role-permission grant with AllActions and Actions
  Models/Entities/GrantAction.cs                  (new) explicit action of a grant
  Models/Entities/UserRole.cs                     (new) user-role link
  Models/Entities/RbacPolicyState.cs              (new) single-row policy version
  Models/RbacPolicySnapshot.cs                    (new) immutable joined policy + Allows + Create
  Models/AccessDecision.cs                        (new) Allowed / Denied / Unavailable
  Models/RbacOptions.cs                           (new) RBAC_BOOTSTRAP_ADMIN_USER_ID
  Models/RbacBootstrapResult.cs                   (new) bootstrap outcome enum
  Models/RbacResult.cs                            (new) admin result union + RbacConflict
  Models/RoleDetails.cs                           (new) role representation
  Models/PermissionDetails.cs                     (new) permission representation
  Models/GrantDetails.cs                          (new) grant representation
  Models/UserRolesDetails.cs                      (new) user roles representation
  Rbac/RbacNames.cs                               (new) name normalization and validation
  Rbac/RbacCatalog.cs                             (new) constant permission, action and role names
  Rbac/RbacPolicyCache.cs                         (new) singleton snapshot holder with atomic swap
  Repositories/IRoleRepository.cs                 (new)
  Repositories/IPermissionRepository.cs           (new)
  Repositories/IGrantRepository.cs                (new)
  Repositories/IUserRoleRepository.cs             (new)
  Repositories/IRbacPolicyRepository.cs           (new)
  Services/IRbacAuthorizer.cs                     (new)
  Services/RbacAuthorizer.cs                      (new)
  Services/IRbacAdminService.cs                   (new)
  Services/RbacAdminService.cs                    (new)
  Services/IRbacBootstrapService.cs               (new)
  Services/RbacBootstrapService.cs                (new)
  Services/RegistrationService.cs                 (mod) assign `user` on activation
  Audit/RbacAudit.cs                              (new) RBAC audit lines
  DependencyInjection.cs                          (mod) RBAC registrations

src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure/
  Persistence/AppDbContext.DbSets.cs              (mod) seven DbSets
  Persistence/EntityTypeConfiguration/Rbac/RoleConfiguration.cs              (new)
  Persistence/EntityTypeConfiguration/Rbac/PermissionConfiguration.cs        (new)
  Persistence/EntityTypeConfiguration/Rbac/PermissionActionConfiguration.cs  (new)
  Persistence/EntityTypeConfiguration/Rbac/GrantConfiguration.cs             (new)
  Persistence/EntityTypeConfiguration/Rbac/GrantActionConfiguration.cs       (new)
  Persistence/EntityTypeConfiguration/Rbac/UserRoleConfiguration.cs          (new)
  Persistence/EntityTypeConfiguration/Rbac/RbacPolicyStateConfiguration.cs   (new)
  Migrations/<timestamp>_Rbac.cs                  (new, generated by dotnet ef)
  Migrations/<timestamp>_Rbac.Designer.cs         (new, generated by dotnet ef)
  Migrations/AppDbContextModelSnapshot.cs         (mod, generated by dotnet ef)
  Repositories/RoleRepository.cs                  (new)
  Repositories/PermissionRepository.cs            (new)
  Repositories/GrantRepository.cs                 (new)
  Repositories/UserRoleRepository.cs              (new)
  Repositories/RbacPolicyRepository.cs            (new)
  DependencyInjection.cs                          (mod) repository registrations

src/FEDept.BackendCourse.GroupA1.Api.Template/
  Authorization/RequirePermissionAttribute.cs     (new)
  Authorization/PermissionRequirement.cs          (new)
  Authorization/PermissionAuthorizationHandler.cs (new)
  Authorization/RbacAuthorizationResultHandler.cs (new)
  Authorization/RbacPolicyHealthCheck.cs          (new)
  Authorization/RbacStartupService.cs             (new)
  Controllers/RbacAdminController.cs              (new)
  Controllers/RegistrationController.cs           (mod) [AllowAnonymous]
  Controllers/LoginController.cs                  (mod) [AllowAnonymous]
  Contracts/RoleRequest.cs                        (new)
  Contracts/PermissionRequest.cs                  (new)
  Contracts/GrantRequest.cs                       (new)
  Contracts/UserRolesRequest.cs                   (new)
  Contracts/ErrorResponse.cs                      (mod) forbidden, not_found, conflict codes
  DependencyInjection.cs                          (mod) handlers, health check, hosted service, CORS verbs
  Program.cs                                      (mod) .AllowAnonymous() on /health and OpenAPI

tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/
  MigrationTests.cs                               (mod) RBAC schema tests
  Rbac/RbacTestKit.cs                             (new) admin bootstrap, users with roles, cookies, requests
  Rbac/RbacProtectedTestController.cs             (new) test-only protected endpoints
  Rbac/RbacNamesTests.cs                          (new) unit
  Rbac/RbacPolicySnapshotTests.cs                 (new) unit
  Rbac/RbacPolicyCacheTests.cs                    (new) unit
  Rbac/BootstrapTests.cs                          (new) integration
  Rbac/AccessCheckTests.cs                        (new) integration
  Rbac/PolicyConsistencyTests.cs                  (new) integration
  Rbac/EndpointAccessConventionTests.cs           (new) integration
  Rbac/RoleAdminTests.cs                          (new) integration
  Rbac/PermissionAdminTests.cs                    (new) integration
  Rbac/GrantAdminTests.cs                         (new) integration
  Rbac/UserRoleAdminTests.cs                      (new) integration
  Rbac/DefaultRoleTests.cs                        (new) integration
  Rbac/RbacAuditTests.cs                          (new) integration

docs/openapi.yaml                                 (mod) /admin/rbac paths, schemas, responses
.env.example                                      (mod) RBAC_BOOTSTRAP_ADMIN_USER_ID
CLAUDE.md                                         (mod) Architecture lines for the new folders
```

Namespaces follow the folders. Examples: `...Application.Rbac`, `...Api.Template.Authorization`, `...Infrastructure.Persistence.EntityTypeConfiguration.Rbac`, `...Tests.Rbac`.

## 7. Data models

### 7.1 Entities (`Application/Models/Entities/`)

```csharp
public class Role
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;          // normalized, unique
    public string? Description { get; set; }                  // trimmed, <= 500, empty -> null
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class Permission
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;          // normalized, unique
    public string? Description { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<PermissionAction> Actions { get; set; } = [];
}

public class PermissionAction
{
    public Guid Id { get; set; }
    public Guid PermissionId { get; set; }
    public string Name { get; set; } = string.Empty;          // normalized; unique per permission
}

public class Grant
{
    public Guid Id { get; set; }
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }                    // (RoleId, PermissionId) unique
    public bool AllActions { get; set; }                      // true <=> Actions is empty
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<GrantAction> Actions { get; set; } = [];
}

public class GrantAction
{
    public Guid GrantId { get; set; }
    public Guid PermissionActionId { get; set; }              // PK (GrantId, PermissionActionId)
}

public class UserRole
{
    public Guid UserId { get; set; }
    public Guid RoleId { get; set; }                          // PK (UserId, RoleId)
}

public class RbacPolicyState
{
    public int Id { get; set; }                               // always 1
    public long Version { get; set; }                         // monotonically increasing
    public DateTimeOffset UpdatedAt { get; set; }
}
```

### 7.2 Mapping (`Infrastructure/Persistence/EntityTypeConfiguration/Rbac/`, Fluent API)

| Entity | Key | Columns and constraints | Relationships (delete behavior) | Indexes |
| --- | --- | --- | --- | --- |
| `Role` | `Id` | `Name` required, max 64; `Description` max 500 | — | unique `Name` |
| `Permission` | `Id` | `Name` required, max 64; `Description` max 500 | `HasMany(Actions).WithOne().HasForeignKey(PermissionId)` **Cascade** | unique `Name` |
| `PermissionAction` | `Id` | `Name` required, max 64 | (from `Permission`) | unique `(PermissionId, Name)` |
| `Grant` | `Id` | `AllActions` required | `HasOne<Role>()` **Restrict**; `HasOne<Permission>()` **Restrict**; `HasMany(Actions).WithOne().HasForeignKey(GrantId)` **Cascade** | unique `(RoleId, PermissionId)`; `PermissionId` |
| `GrantAction` | `(GrantId, PermissionActionId)` | — | `HasOne<PermissionAction>().WithMany().HasForeignKey(PermissionActionId)` **Restrict** | `PermissionActionId` |
| `UserRole` | `(UserId, RoleId)` | — | `HasOne<User>()` **Restrict**; `HasOne<Role>()` **Restrict** | `RoleId` (the PK covers `UserId`) |
| `RbacPolicyState` | `Id` (`ValueGeneratedNever`) | `Version` required | — | — |

`RbacPolicyStateConfiguration` seeds `HasData(new RbacPolicyState { Id = 1, Version = 0, UpdatedAt = DateTimeOffset.UnixEpoch })`.

Cascade is used only inside one aggregate: the actions of a permission and the actions of a grant. Every relationship between independent entities is **Restrict**, so a role in use cannot silently disappear from users.

### 7.3 Snapshot (`Application/Models/RbacPolicySnapshot.cs`)

```csharp
public sealed class RbacPolicySnapshot
{
    public long Version { get; }

    // roleId -> permission name -> allowed action names; all-actions grants are expanded
    // to the permission's current actions when the snapshot is built.
    private readonly FrozenDictionary<Guid, FrozenDictionary<string, FrozenSet<string>>> _grants;

    // Throws InvalidOperationException("RBAC policy is inconsistent.") when:
    //  - a grant references a permission that is not in `permissions`;
    //  - AllActions is true and Actions is not empty, or AllActions is false and Actions is empty;
    //  - a GrantAction references an action that does not belong to the grant's permission.
    public static RbacPolicySnapshot Create(long version, IReadOnlyCollection<Permission> permissions, IReadOnlyCollection<Grant> grants);

    // true when any role in roleIds allows permission@action (ordinal compare, lowercase inputs)
    public bool Allows(IReadOnlyCollection<Guid> roleIds, string permission, string action);
}
```

### 7.4 Other Application models (`Application/Models/`)

```csharp
public enum AccessDecision { Allowed, Denied, Unavailable }

public enum RbacBootstrapResult { Completed, NotNeeded, NoAdminConfigured, AdminNotFound }

public sealed class RbacOptions
{
    public const string BootstrapAdminUserIdKey = "RBAC_BOOTSTRAP_ADMIN_USER_ID";
    public string? BootstrapAdminUserId { get; set; }   // empty or a GUID
}

public abstract record RbacResult<T>
{
    public sealed record Ok(T Value) : RbacResult<T>;
    public sealed record Invalid(string Field, string Message) : RbacResult<T>;   // -> 400
    public sealed record NotFound : RbacResult<T>                                  // -> 404
    {
        public static NotFound Instance { get; } = new();
    }
    public sealed record Conflict(RbacConflict Reason) : RbacResult<T>;           // -> 409
}

public enum RbacConflict { NameTaken, GrantExists, InUse, ActionInUse, LastAdmin, UserNotActive }   // same file as RbacResult

public sealed record RoleDetails(Guid Id, string Name, string? Description, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record PermissionDetails(Guid Id, string Name, string? Description, IReadOnlyList<string> Actions,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record GrantDetails(Guid Id, Guid RoleId, Guid PermissionId, bool AllActions, IReadOnlyList<string> Actions,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);   // AllActions => Actions is []

public sealed record UserRolesDetails(Guid UserId, IReadOnlyList<Guid> RoleIds);
```

### 7.5 Validation rules (`Application/Rbac/RbacNames.cs`)

```csharp
public static class RbacNames
{
    public const int MaxDescriptionLength = 500;
    public const int MaxActions = 64;

    // trim, ToLowerInvariant, then ^[a-z][a-z0-9._-]{0,63}$ ; false for null
    public static bool TryNormalize(string? value, out string normalized);

    // trim; "" -> null
    public static string? NormalizeDescription(string? value);
}
```

| Input | Rule | Failure |
| --- | --- | --- |
| role/permission `name` | `TryNormalize` | 400 `name` |
| `description` | `NormalizeDescription`, length ≤ 500 | 400 `description` |
| permission `actions` | 1-64 items, each `TryNormalize`, no repeats after normalization | 400 `actions` |
| grant `actions` | null or `[]` = all; otherwise each `TryNormalize`, no repeats, each one in the permission's actions | 400 `actions` |
| `roleIds` | no repeats | 400 `roleIds` |
| path ids, body ids | valid GUID, required where marked | 400 (model binding) |

### 7.6 Constants (`Application/Rbac/RbacCatalog.cs`)

```csharp
public static class RbacCatalog
{
    public const string RbacPermission = "rbac";
    public const string ManageAction = "manage";
    public const string UsersPermission = "users";
    public static readonly string[] UsersActions = ["read", "read_any", "update", "update_any", "delete", "delete_any", "list"];
    public static readonly string[] UserRoleActions = ["read", "update", "delete"];
    public const string AdminRole = "admin";
    public const string UserRole = "user";
}
```

## 8. Interfaces and contracts

### 8.1 Repositories (`Application/Repositories/`, implemented in `Infrastructure/Repositories/`, all scoped)

```csharp
public interface IRoleRepository
{
    Task<IReadOnlyList<Role>> ListAsync(CancellationToken ct);                          // no tracking, ordered by Name
    Task<Role?> FindAsync(Guid id, CancellationToken ct);                               // tracked
    Task<int> CountExistingAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    Task<bool> IsInUseAsync(Guid id, CancellationToken ct);                             // any Grant or UserRole row
    void Add(Role role);
    void Remove(Role role);
}

public interface IPermissionRepository
{
    Task<IReadOnlyList<Permission>> ListAsync(CancellationToken ct);                    // no tracking, with Actions, ordered by Name
    Task<Permission?> FindAsync(Guid id, CancellationToken ct);                         // tracked, with Actions
    Task<bool> HasGrantsAsync(Guid id, CancellationToken ct);
    Task<bool> AnyExplicitlyGrantedAsync(IReadOnlyCollection<Guid> actionIds, CancellationToken ct); // any GrantAction row
    void Add(Permission permission);
    void Remove(Permission permission);
}

public interface IGrantRepository
{
    Task<IReadOnlyList<Grant>> ListAsync(CancellationToken ct);                         // no tracking, with Actions, ordered by CreatedAt, Id
    Task<Grant?> FindAsync(Guid id, CancellationToken ct);                              // tracked, with Actions
    void Add(Grant grant);
    void Remove(Grant grant);
}

public interface IUserRoleRepository
{
    Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, CancellationToken ct);      // no tracking, ordered
    // deletes the user's links at once (ExecuteDelete) and stages the new ones for IUnitOfWork.SaveChangesAsync; call inside a transaction
    Task ReplaceAsync(Guid userId, IReadOnlyCollection<Guid> roleIds, CancellationToken ct);
    // SELECT ... FOR SHARE on the RbacPolicyStates row first, as its own statement, so it waits for a running bootstrap and the
    // insert then sees its roles; then INSERT ... SELECT Id FROM Roles WHERE Name = roleName ON CONFLICT DO NOTHING;
    // no-op when the role is missing; call inside a transaction
    Task AssignIfMissingAsync(Guid userId, string roleName, CancellationToken ct);
    // links roleId to every Active user that has no UserRoles row
    Task AssignToActiveUsersWithoutRolesAsync(Guid roleId, CancellationToken ct);
    void Add(UserRole link);
}

public interface IRbacPolicyRepository
{
    Task<long> GetVersionAsync(CancellationToken ct);
    // SELECT ... FOR UPDATE on the single row; call inside a transaction (DP-4)
    Task<long> LockVersionAsync(CancellationToken ct);
    // Version = Version + 1, UpdatedAt = now; returns the new version
    Task<long> IncrementVersionAsync(DateTimeOffset now, CancellationToken ct);
    // reads version, permissions with actions, and grants with actions in one REPEATABLE READ transaction,
    // then RbacPolicySnapshot.Create; throws when inconsistent; never call inside another transaction
    Task<RbacPolicySnapshot> LoadSnapshotAsync(CancellationToken ct);
    Task<bool> IsConfigurationEmptyAsync(CancellationToken ct);                        // no Roles and no Permissions (A-2)
    // true when some UserRoles row reaches a grant on `permission` that is AllActions or lists `action`,
    // and `action` exists for that permission; sees the current transaction's saved changes
    Task<bool> AnyUserHasPermissionAsync(string permission, string action, CancellationToken ct);
}
```

The existing `IUserRepository.FindByIdAsync` is reused to check that a user exists. `IUnitOfWork`/`ITransaction` are reused unchanged.

### 8.2 Services (`Application/Services/`)

```csharp
public interface IRbacAuthorizer                     // RbacAuthorizer, scoped
{
    // Allowed / Denied per FR-2; Unavailable when the version, snapshot or user roles cannot be read (FR-5)
    Task<AccessDecision> AuthorizeAsync(Guid userId, string permission, string action, CancellationToken ct);
    // brings the snapshot up to date; false when it cannot be loaded
    Task<bool> IsPolicyAvailableAsync(CancellationToken ct);
}

public interface IRbacBootstrapService               // RbacBootstrapService, scoped
{
    Task<RbacBootstrapResult> BootstrapAsync(Guid? adminUserId, CancellationToken ct);
}

public interface IRbacAdminService                   // RbacAdminService, scoped
{
    Task<IReadOnlyList<RoleDetails>> ListRolesAsync(CancellationToken ct);
    Task<RbacResult<RoleDetails>> CreateRoleAsync(Guid actorUserId, string name, string? description, CancellationToken ct);
    Task<RbacResult<RoleDetails>> ReplaceRoleAsync(Guid actorUserId, Guid roleId, string name, string? description, CancellationToken ct);
    Task<RbacResult<Guid>> DeleteRoleAsync(Guid actorUserId, Guid roleId, CancellationToken ct);

    Task<IReadOnlyList<PermissionDetails>> ListPermissionsAsync(CancellationToken ct);
    Task<RbacResult<PermissionDetails>> CreatePermissionAsync(Guid actorUserId, string name, string? description,
        IReadOnlyList<string?> actions, CancellationToken ct);
    Task<RbacResult<PermissionDetails>> ReplacePermissionAsync(Guid actorUserId, Guid permissionId, string name, string? description,
        IReadOnlyList<string?> actions, CancellationToken ct);
    Task<RbacResult<Guid>> DeletePermissionAsync(Guid actorUserId, Guid permissionId, CancellationToken ct);

    Task<IReadOnlyList<GrantDetails>> ListGrantsAsync(CancellationToken ct);
    Task<RbacResult<GrantDetails>> CreateGrantAsync(Guid actorUserId, Guid roleId, Guid permissionId,
        IReadOnlyList<string?>? actions, CancellationToken ct);
    Task<RbacResult<GrantDetails>> ReplaceGrantAsync(Guid actorUserId, Guid grantId, Guid roleId, Guid permissionId,
        IReadOnlyList<string?>? actions, CancellationToken ct);
    Task<RbacResult<Guid>> DeleteGrantAsync(Guid actorUserId, Guid grantId, CancellationToken ct);

    Task<RbacResult<UserRolesDetails>> GetUserRolesAsync(Guid actorUserId, Guid userId, CancellationToken ct);
    Task<RbacResult<UserRolesDetails>> ReplaceUserRolesAsync(Guid actorUserId, Guid userId, IReadOnlyList<Guid> roleIds,
        CancellationToken ct);
}
```

**Behavior of `RbacAdminService`** (every mutating method follows the admin change flow in section 5):

| Method | 400 | 404 | 409 | Success effect |
| --- | --- | --- | --- | --- |
| `CreateRoleAsync` | name, description | — | `NameTaken` (unique violation) | new role, version+1 |
| `ReplaceRoleAsync` | name, description | role | `NameTaken` | name and description replaced, `UpdatedAt` set |
| `DeleteRoleAsync` | — | role | `InUse` (`IsInUseAsync`) | role removed |
| `CreatePermissionAsync` | name, description, actions | — | `NameTaken` | permission + actions |
| `ReplacePermissionAsync` | name, description, actions | permission | `ActionInUse` (removed action has a `GrantAction`), `NameTaken`, `LastAdmin` | name, description replaced. Removed actions are deleted and new actions added. Kept actions keep their ids. All-actions grants follow automatically. |
| `DeletePermissionAsync` | — | permission | `InUse` (`HasGrantsAsync`) | permission and its actions removed |
| `CreateGrantAsync` | actions (format, repeat, not in permission) | role, permission | `GrantExists` (unique violation), `LastAdmin` | grant; `AllActions = actions is null or empty` |
| `ReplaceGrantAsync` | as create | grant, role, permission | `GrantExists`, `LastAdmin` | all fields and actions replaced |
| `DeleteGrantAsync` | — | grant | `LastAdmin` | grant and its actions removed |
| `GetUserRolesAsync` | — | user | — | read only, no version change |
| `ReplaceUserRolesAsync` | repeated id | user, any role | `UserNotActive` (user is not `Active`), `LastAdmin` | links replaced |

Order of checks: 400 first, then 404, then 409. The `LastAdmin` check (`AnyUserHasPermissionAsync(RbacCatalog.RbacPermission, RbacCatalog.ManageAction)`) runs after `SaveChangesAsync` and before `IncrementVersionAsync` in every mutating method. For roles it can never fail, and running it everywhere keeps one code path.

**`RbacBootstrapService.BootstrapAsync`.** It begins a transaction, then calls `LockVersionAsync`, then:

- If `IsConfigurationEmptyAsync` is false: return `NotNeeded`.
- If `adminUserId` is null: log `BootstrapSkipped("no_admin_configured")` and return `NoAdminConfigured`.
- If `IUserRepository.FindByIdAsync` returns null: log `BootstrapSkipped("admin_not_found")` and return `AdminNotFound`.
- Otherwise:
  1. Add the FR-15 catalog: permissions, actions, roles and grants (DP-6).
  2. Add the `UserRole(admin, adminRole)` link, then call `SaveChangesAsync`.
  3. Call `AssignToActiveUsersWithoutRolesAsync(userRole.Id)`.
  4. Call `IncrementVersionAsync`, commit, log `PolicyVersionChanged(null, version)`, and return `Completed`.

**`RbacAuthorizer`** follows the access check flow in section 5. `IsPolicyAvailableAsync` runs steps 1-2 only.

**`RegistrationService` change.** The constructor gains `IUserRoleRepository userRoles`. Inside the existing transaction, `userRoles.AssignIfMissingAsync(user.Id, RbacCatalog.UserRole, ct)` is called in two places, before the commit:

- in `ActivateAsync`, right after `TryActivateAsync` returns true;
- in `RegisterAsync`, right after `SaveChangesAsync` when confirmation is off and the user is created `Active` (A-7).

Bootstrap holds `FOR UPDATE` on the policy row until it commits. `AssignIfMissingAsync` takes `FOR SHARE` on that row first, so an activation during bootstrap waits and then sees the new `user` role. Without the wait, the activation would see no role and commit after bootstrap's assignment to role-less users had already run, leaving the user with no role. Activations share the lock and do not wait for each other.

### 8.3 Policy cache (`Application/Rbac/RbacPolicyCache.cs`, singleton)

```csharp
public sealed class RbacPolicyCache(RbacAudit audit)
{
    // Returns a snapshot with Version >= databaseVersion.
    // Fast path: the current snapshot is new enough, so return it without locking.
    // Otherwise take a SemaphoreSlim(1, 1), check again, await load(ct), publish the result with Volatile.Write,
    // and log SnapshotReloaded(version).
    // If load throws anything except OperationCanceledException: clear the current snapshot,
    // log SnapshotReloadFailed(exception type name), and return null.
    public Task<RbacPolicySnapshot?> GetAsync(long databaseVersion,
        Func<CancellationToken, Task<RbacPolicySnapshot>> load, CancellationToken ct);
}
```

### 8.4 Audit (`Application/Audit/RbacAudit.cs`, singleton)

The class takes an `ILogger<RbacAudit>`. Every line starts with `RBAC audit EventName={EventName}`, followed by these fields:

| Method | Level | Fields |
| --- | --- | --- |
| `AdminOperation(Guid actorUserId, string operation, string? entityType, Guid? entityId, long? policyVersion, string result, string? category)` | Information | `ActorUserId`, `Operation` (controller action name: `CreateRole`, `ReplaceRole`, `DeleteRole`, `CreatePermission`, `ReplacePermission`, `DeletePermission`, `CreateGrant`, `ReplaceGrant`, `DeleteGrant`, `GetUserRoles`, `ReplaceUserRoles`), `EntityType` (`role`, `permission`, `grant`, `user`), `EntityId`, `PolicyVersion`, `Result` (`success`, `invalid`, `not_found`, `conflict`, `failure`), `Category` (conflict code or invalid field) |
| `AccessRejected(Guid actorUserId, string permission, string action, string? operation, string result)` | Information | `ActorUserId`, `Permission`, `Action`, `Operation` (A-6), `Result` (`denied`, `unavailable`) |
| `PolicyVersionChanged(Guid? actorUserId, long version)` | Information | `ActorUserId`, `Version` |
| `SnapshotReloaded(long version)` | Information | `Version` |
| `SnapshotReloadFailed(string errorType)` | Error | `ErrorType` |
| `BootstrapSkipped(string reason)` | Warning | `Reason` (`no_admin_configured`, `admin_not_found`, `error`) |

Where each event is written:

- Rejected admin operations:
  - 400 from the service: `AdminOperation(..., "invalid", field)`.
  - 400 from model binding: `RbacAdminController.OnActionExecuting`, as `AdminOperation(actor, actionName, null, null, null, "invalid", null)`.
  - 404: `"not_found"`.
  - 409: `"conflict"` with the code from section 8.6.
  - 403 and 503 at authorization: `AccessRejected` from `PermissionAuthorizationHandler`, with permission `rbac`, action `manage` and the operation id.
  - 503 from a DB failure inside the service: `"failure"`, after which the exception propagates to `DependencyFailureHandler`.
- Successful changes write `AdminOperation(..., "success")` with the new version, plus `PolicyVersionChanged(actor, version)`.

### 8.5 Api authorization (`src/FEDept.BackendCourse.GroupA1.Api.Template/Authorization/`)

```csharp
// AuthorizeAttribute makes AccessCookieAuthenticationHandler authenticate the endpoint (it looks for IAuthorizeData)
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute(string permission, string action) : AuthorizeAttribute, IAuthorizationRequirementData
{
    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new PermissionRequirement(permission, action)];
}

public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public PermissionRequirement(string permission, string action)   // stores ToLowerInvariant() of both
    public string Permission { get; }
    public string Action { get; }
}

// scoped; registered as IAuthorizationHandler
public sealed class PermissionAuthorizationHandler(IRbacAuthorizer authorizer, RbacAudit audit)
    : AuthorizationHandler<PermissionRequirement>
{
    public const string DeniedReason = "denied";
    public const string UnavailableReason = "unavailable";
    // not authenticated -> return without calling RBAC
    // userId from the "sub" claim; ct = HttpContext.RequestAborted (context.Resource is HttpContext)
    // Allowed -> Succeed; Denied/Unavailable -> AccessRejected audit + Fail(new AuthorizationFailureReason(this, reason))
}

// singleton; registered as IAuthorizationMiddlewareResultHandler (replaces the default)
public sealed class RbacAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    // Forbidden + any failure reason "unavailable" -> 503 ErrorResponses.ServiceUnavailable
    // Forbidden otherwise -> 403 ErrorResponses.Forbidden
    // anything else -> new AuthorizationMiddlewareResultHandler().HandleAsync(...)
}

// registered with AddHealthChecks().AddCheck<RbacPolicyHealthCheck>("rbac")
public sealed class RbacPolicyHealthCheck(IRbacAuthorizer authorizer, IRbacPolicyRepository policy, IOptions<RbacOptions> options)
    : IHealthCheck
{
    // !IsPolicyAvailableAsync -> Unhealthy
    // admin id set && IsConfigurationEmptyAsync -> Unhealthy (bootstrap skipped or failed; a restart retries it)
    // otherwise Healthy
}

// registered with AddHostedService<RbacStartupService>()
public sealed class RbacStartupService(IServiceScopeFactory scopes, IOptions<RbacOptions> options, RbacAudit audit) : IHostedService
{
    // StartAsync: see "Startup flow"; Guid.TryParse(options.Value.BootstrapAdminUserId) -> adminId or null;
    // a bootstrap exception (not cancellation) -> BootstrapSkipped("error"); StopAsync -> Task.CompletedTask
}
```

### 8.6 HTTP API (`Controllers/RbacAdminController.cs`)

```csharp
[ApiController]
[Route("admin/rbac")]
[RequirePermission(RbacCatalog.RbacPermission, RbacCatalog.ManageAction)]
public sealed class RbacAdminController(IRbacAdminService service, RbacAudit audit) : ControllerBase, IActionFilter
```

The actor is `Guid.Parse(User.FindFirst("sub")!.Value)`. `OnActionExecuting` writes the audit line for invalid `ModelState` (section 8.4). `OnActionExecuted` does nothing.

| Method and path | Action name | Body | Success |
| --- | --- | --- | --- |
| `GET /admin/rbac/roles` | `ListRoles` | — | 200 `RoleDetails[]` |
| `POST /admin/rbac/roles` | `CreateRole` | `RoleRequest` | 201 `RoleDetails` |
| `PUT /admin/rbac/roles/{roleId}` | `ReplaceRole` | `RoleRequest` | 200 `RoleDetails` |
| `DELETE /admin/rbac/roles/{roleId}` | `DeleteRole` | — | 204 |
| `GET /admin/rbac/permissions` | `ListPermissions` | — | 200 `PermissionDetails[]` |
| `POST /admin/rbac/permissions` | `CreatePermission` | `PermissionRequest` | 201 `PermissionDetails` |
| `PUT /admin/rbac/permissions/{permissionId}` | `ReplacePermission` | `PermissionRequest` | 200 `PermissionDetails` |
| `DELETE /admin/rbac/permissions/{permissionId}` | `DeletePermission` | — | 204 |
| `GET /admin/rbac/grants` | `ListGrants` | — | 200 `GrantDetails[]` |
| `POST /admin/rbac/grants` | `CreateGrant` | `GrantRequest` | 201 `GrantDetails` |
| `PUT /admin/rbac/grants/{grantId}` | `ReplaceGrant` | `GrantRequest` | 200 `GrantDetails` |
| `DELETE /admin/rbac/grants/{grantId}` | `DeleteGrant` | — | 204 |
| `GET /admin/rbac/users/{userId}/roles` | `GetUserRoles` | — | 200 `UserRolesDetails` |
| `PUT /admin/rbac/users/{userId}/roles` | `ReplaceUserRoles` | `UserRolesRequest` | 200 `UserRolesDetails` |

Route ids are `Guid` parameters with no route constraint. An invalid GUID is then a model-binding **400**, not a routing 404, and it comes after the 401/403 check.

**Requests** (`Contracts/`, same style as `LoginResendRequest`):

```csharp
public sealed record RoleRequest([Required] string? Name, string? Description);
public sealed record PermissionRequest([Required] string? Name, string? Description, [Required] string?[]? Actions);
public sealed record GrantRequest([Required] Guid? RoleId, [Required] Guid? PermissionId, string?[]? Actions);
public sealed record UserRolesRequest([Required] Guid[]? RoleIds);
```

**Result mapping**:

- `Ok` → 200, 201 or 204.
- `Invalid(field, message)` → `ModelState.AddModelError(field, message)`, then `ValidationProblem(ModelState)` (400 `application/problem+json`).
- `NotFound` → 404 `ErrorResponses.NotFound`.
- `Conflict` → 409 with the matching `ErrorResponse`.

**`ErrorResponses` additions** (`Contracts/ErrorResponse.cs`):

| Field | `code` | `message` |
| --- | --- | --- |
| `Forbidden` | `forbidden` | You do not have permission to perform this operation. |
| `NotFound` | `not_found` | The requested item was not found. |
| `NameTaken` | `name_taken` | The name is already taken. |
| `GrantExists` | `grant_exists` | The role already has a grant for this permission. |
| `InUse` | `in_use` | The item is in use and cannot be deleted. |
| `ActionInUse` | `action_in_use` | An action being removed belongs to a role grant. |
| `LastAdmin` | `last_admin` | The change would leave no user who can manage access control. |
| `UserNotActive` | `user_not_active` | Roles can be changed only for an active user. |

**Responses common to every admin operation**:

- **401** `invalid_session`.
- **403** `forbidden` (no `rbac@manage`) or `csrf_rejected`.
- **503** `service_unavailable` (policy or database unavailable).

### 8.7 Configuration, DI and pipeline changes

| Item | Change |
| --- | --- |
| `RBAC_BOOTSTRAP_ADMIN_USER_ID` (env var / config key) | optional; a GUID of an existing user. `AddApplication` registers `AddOptions<RbacOptions>().Configure(o => o.BootstrapAdminUserId = configuration[RbacOptions.BootstrapAdminUserIdKey]).Validate(empty or Guid.TryParse, "RBAC_BOOTSTRAP_ADMIN_USER_ID must be a GUID.").ValidateOnStart()`. Documented in `.env.example`. |
| `AddApplication` | `RbacAudit`, `RbacPolicyCache` singletons; `IRbacAuthorizer`, `IRbacAdminService`, `IRbacBootstrapService` scoped |
| `AddInfrastructure` | the five repositories, scoped |
| `AddApi` | `AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>()`; `AddSingleton<IAuthorizationMiddlewareResultHandler, RbacAuthorizationResultHandler>()`; `.AddCheck<RbacPolicyHealthCheck>("rbac")` on the existing `AddHealthChecks()`; `AddHostedService<RbacStartupService>()`; CORS `.WithMethods("GET", "POST", "PUT", "DELETE")` |
| `Program.cs` | `app.MapOpenApi().AllowAnonymous();` and `app.MapHealthChecks("/health").WithName("GetHealth").AllowAnonymous();` (NFR-1). Nothing is registered here. |
| `RegistrationController`, `LoginController` | `[AllowAnonymous]` on the class (NFR-1; no change in behavior) |
| `docs/openapi.yaml` | tag `Rbac`; the 14 operations with `security: [accessCookie: []]`; schemas `RoleRequest`, `PermissionRequest`, `GrantRequest`, `UserRolesRequest`, `RoleDetails`, `PermissionDetails`, `GrantDetails`, `UserRolesDetails`; responses `Forbidden`, `NotFound`, `RbacConflict`, `RbacBadRequest`; `ErrorResponse.code` enum extended with the codes from section 8.6; the `accessCookie` description says the `/admin/rbac` endpoints require it. |

Lifetimes follow the DI rule:

- The cache, audit and result handler are singletons that depend only on singletons.
- Everything that touches a repository is scoped.
- The hosted service is a singleton and uses `IServiceScopeFactory`.

## 9. Error handling

| Situation | Where it is detected | Response | Logged as |
| --- | --- | --- | --- |
| No or invalid access cookie, inactive user | `AccessCookieAuthenticationHandler` (unchanged) | 401 `invalid_session` | `AuthAudit.AccessRejected` (existing) |
| No matching grant | `PermissionAuthorizationHandler` | 403 `forbidden` | `RbacAudit.AccessRejected(..., "denied")` |
| Version read, snapshot load, integrity check or user-role read fails | `RbacAuthorizer`/`RbacPolicyCache` → `Unavailable` | 503 `service_unavailable` | `SnapshotReloadFailed` (load) + `AccessRejected(..., "unavailable")` |
| Malformed JSON, missing required field, invalid GUID | MVC model binding (`[ApiController]`) | 400 `ValidationProblem` | `AdminOperation(..., "invalid")` from `OnActionExecuting` |
| Name, description or action rule broken | `RbacAdminService` → `Invalid` | 400 `ValidationProblem` (field key) | `AdminOperation(..., "invalid", field)` |
| Target missing | `RbacAdminService` → `NotFound` | 404 `not_found` | `AdminOperation(..., "not_found")` |
| Unique violation | `IUnitOfWork.SaveChangesAsync` → `UniqueConstraintViolationException` → `Conflict(NameTaken / GrantExists)` | 409 | `AdminOperation(..., "conflict", code)` |
| In use, action in use, last admin, user not active | `RbacAdminService` → `Conflict` | 409 | `AdminOperation(..., "conflict", code)` |
| DB outage during an admin change | exception → `DependencyFailureHandler` (existing) | 503 `service_unavailable` | `AdminOperation(..., "failure")` + `AuthAudit.DependencyUnavailable("db")` |
| Bootstrap error at startup | `RbacStartupService` catches it | app starts; `/health` Unhealthy while the configuration is empty; a restart retries | `BootstrapSkipped("error")` |
| Invalid `RBAC_BOOTSTRAP_ADMIN_USER_ID` | options validation | startup fails with `OptionsValidationException` | — |

Every rejection that happens after the transaction began disposes the transaction without a commit (rollback) and calls `IUnitOfWork.DiscardChanges()`. The policy version and the data stay as they were (FR-12).

## 10. Test strategy

xUnit with the existing `RegistrationTestFactory` (Testcontainers PostgreSQL, one container per test class, a real HTTP pipeline). `CapturingLoggerProvider` is used for audit checks.

`RbacTestKit` (`tests/.../Rbac/RbacTestKit.cs`):

- `EnsureAdminAsync(IServiceProvider)` returns `(Guid Id, string Email)`. It is idempotent per database: it returns the user who holds `admin`, or creates an active user and calls `IRbacBootstrapService.BootstrapAsync`.
- `CreateUserWithRolesAsync(IServiceProvider, params string[] roleNames)` inserts an active user (through `AuthTestKit.CreateUserAsync`) and `UserRoles` rows.
- `AccessCookieAsync(HttpClient, string email)` signs in through `AuthTestKit.LoginAsync` and returns the `access_token=...` cookie header value.
- `SendAsync(HttpClient, HttpMethod, string path, string cookie, object? body = null)`.
- `GetVersionAsync(IServiceProvider)`.
- `UniqueName(string prefix)` returns `prefix + Guid.NewGuid().ToString("N")[..20]`. The result matches the name pattern and keeps tests in one container apart.

`RbacProtectedTestController` (`[ApiController]`, `[Route("test/rbac")]`, in the test assembly):

- `GET /test/rbac/users/{userId}` is marked `[RequirePermission("users", "read")]`. It increments a static `Calls` counter and returns 404 when `IUserRepository.FindByIdAsync` finds nothing, otherwise 200.
- `GET /test/rbac/users` is marked `[RequirePermission("USERS", "List")]`, which proves the normalization. It returns 200.

| Test file | Kind | What it covers |
| --- | --- | --- |
| `RbacNamesTests` | unit | trim and lowercase, pattern, 64-character limit, description `""` becomes `null` |
| `RbacPolicySnapshotTests` | unit | allow, default deny (no roles, unknown permission, unknown action), union of roles, all actions including an action added later (rebuilt), explicit actions only, integrity errors throw |
| `RbacPolicyCacheTests` | unit | reuse when current; reload when the version is newer; a failed load clears the snapshot and returns null; the next call retries; concurrent callers load once |
| `BootstrapTests` | integration | catalog and grants per FR-15; the admin gets `admin`; active role-less users get `user`; pending users do not; a second run gives `NotNeeded` and changes nothing; `NoAdminConfigured` and `AdminNotFound` write nothing; startup with the env var bootstraps; an unknown admin id at startup gives `/health` 503, a valid one 200; an invalid GUID fails startup |
| `AccessCheckTests` | integration | 401 without a cookie and the handler is not called; 403 without a grant (standard body, `Calls` unchanged); 403, not 404, for an unknown id without permission; allowed through the second of two roles; an all-actions grant allows `list`; a user with no roles is denied; normalization |
| `PolicyConsistencyTests` | integration | `/health` is Healthy after startup; a direct DB change plus a version bump is picked up by the next request with the same cookie; an inconsistent policy (a grant action from another permission) plus a bump gives 503 and the handler is not called; fixing the data plus a bump restores 200 |
| `EndpointAccessConventionTests` | integration | every endpoint outside the test assembly has `IAllowAnonymous` or a `PermissionRequirement` |
| `RoleAdminTests` | integration | list, create, replace, delete; 400 rules; 404; 409 name taken and in use; 401; 403 for a non-admin; 404 only after 403 (non-admin gets 403 for a random id); version +1 per change; a failed change leaves the version; CORS preflight allows PUT and DELETE |
| `PermissionAdminTests` | integration | CRUD; 1-64 actions; a repeated action gives 400; removing an explicitly granted action gives 409; removing one under an all-actions grant succeeds and an added action is then allowed; delete in use gives 409; renaming `rbac` gives 409 `last_admin` |
| `GrantAdminTests` | integration | CRUD; all versus explicit representation; an action not in the permission gives 400; a duplicate pair gives 409; a missing role or permission gives 404; deleting the admin's `rbac` grant gives 409 `last_admin` with data and version unchanged (rollback); dynamic update: 403 → grant → 200 with the same cookie |
| `UserRoleAdminTests` | integration | GET/PUT; repeated id 400; unknown user or role 404; empty list removes all roles and protected calls give 403; removing the last admin's role gives 409 with links and version unchanged; a pending user gives 409 `user_not_active` with no links |
| `DefaultRoleTests` | integration | OTP confirmation assigns `user`; a pending user has no role; registration with confirmation off assigns `user`; no `user` role means activation still succeeds; an activation during an open bootstrap waits on the policy row lock and then gets `user` |
| `RbacAuditTests` | integration | one line per event type in section 8.4 with the required fields; no description, body, cookie or JWT text in any captured line |
| `MigrationTests` (mod) | integration | RBAC tables exist; the `RbacPolicyStates` row has `Id = 1, Version = 0`; a duplicate role name violates a unique index |

Tests that depend on "one admin only" (the last-admin cases) never grant `rbac@manage` to another user in the same class. A test that needs an empty RBAC configuration while its class bootstraps creates its own `RegistrationTestFactory` inside the test. These are the env-var startup bootstrap test and the "no `user` role" activation test.

Coverage: `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --collect:"XPlat Code Coverage"` (the existing `coverlet.collector`). The `line-rate` of each generated `coverage.cobertura.xml` is read.

## 11. Overall acceptance criteria

(D) = derived from the requirements. The rest restate the source.

- **AC-1** A request with a valid session to an endpoint whose `permission@action` is granted by at least one of the user's roles runs the handler (FR-1, FR-2; source 1.2 (1)).
- **AC-2** An authenticated user with no matching grant, including a user with no roles, gets **403** `forbidden`. The handler does not run, and an unknown resource id still gives **403** (FR-2, FR-4; source 1.2 (2), 1.4).
- **AC-3** Without an active session the response is **401** `invalid_session`, and RBAC is not called (FR-3).
- **AC-4** An all-actions grant allows every current and later-added action of the permission. An explicit grant allows only its listed actions (FR-2, FR-9, FR-10).
- **AC-5** When the policy cannot be loaded or confirmed, protected requests get **503** and their handlers do not run. After the data is fixed, the next request reloads and succeeds (FR-5, FR-6).
- **AC-6** After startup, `/health` is `Healthy` only when a snapshot is loaded. With the database unreachable it is `Unhealthy`, and so it is while the admin id is set and the configuration is empty (FR-7).
- **AC-7** After a committed admin change, the next request from the same session (same cookie) uses the new policy without a restart (FR-6, FR-17; source 1.2 (4)).
- **AC-8** Role endpoints behave as in section 8.6 and FR-8, including normalization, the representation, **409** for duplicates and deleting a role in use.
- **AC-9** Permission endpoints behave as in FR-9, including 1-64 unique actions, **409** for removing an explicitly granted action, and an all-actions grant shrinking with the action set.
- **AC-10** Grant endpoints behave as in FR-10, including one grant per pair, `allActions: true, actions: []` for all actions, and **400** for an action outside the permission.
- **AC-11** User role endpoints behave as in FR-11. An empty list removes every role, after which protected requests give **403**. A role change for a user who is not `active` gives **409** `user_not_active`.
- **AC-12** Every successful admin change increments `RbacPolicyStates.Version` by exactly 1. A rejected or failed change leaves data and version unchanged (FR-12).
- **AC-13** Any change that would leave no holder of `rbac@manage` gets **409** `last_admin` and is rolled back (FR-13).
- **AC-14** Admin endpoints give **403** to a user without `rbac@manage`, even for nonexistent ids, and **401** without a session (FR-14).
- **AC-15** Bootstrap creates exactly the FR-15 catalog, assigns `admin` and `user` as specified, runs only on an empty configuration, and changes nothing on a repeat run. It has no HTTP endpoint (FR-15).
- **AC-16** Moving a user to `active` assigns `user` in the same transaction. A pending user has no role (FR-16; source 1.2 (7)).
- **AC-17** Each error case in FR-18 returns the listed status (400, 404 or 409) with the codes from section 8.6.
- **AC-18** Each audit event in FR-19 is written with its required fields. No log line contains a JWT, cookie, password, hash, `description` value or request body (FR-19, NFR-5).
- **AC-19** RBAC response bodies contain only the fields in sections 7.4 and 8.6 (FR-20) (D).
- **AC-20** Automated tests cover allow, deny, the union of roles, all actions and individual actions, rollback, snapshot unavailability and the `user` role on activation. Solution line coverage is ≥ 80% (NFR-3, NFR-4).
- **AC-21** Every API endpoint is either explicitly public or declares a permission. The convention test passes (NFR-1).
- **AC-22** `docs/openapi.yaml` describes all 14 admin operations and their responses. CORS preflight from the configured frontend origin allows `PUT` and `DELETE` (NFR-4).
- **AC-23** The schema has unique indexes on role names, permission names, `(PermissionId, Name)` and `(RoleId, PermissionId)`, plus indexes on `UserRoles.RoleId`, `Grants.PermissionId` and `GrantActions.PermissionActionId`. Relationships between independent entities are `Restrict` (NFR-2) (D).
- **AC-24** `dotnet build` and `dotnet test` pass, `dotnet format --verify-no-changes` passes, `has-pending-model-changes` reports no changes, and `CLAUDE.md` describes `Rbac/`, `Authorization/` and the tests' `Rbac/` folder (NFR-6) (D).

## 12. Risks and mitigations

| Id | Risk | Mitigation |
| --- | --- | --- |
| R-1 | One extra DB round trip per protected request (version and user roles). | Both are primary-key or indexed lookups. The snapshot avoids joining four tables per request. |
| R-2 | The `FOR UPDATE` lock on one row serializes admin writes. | Admin traffic is low. The lock gives correct version numbers and a race-free last-admin check (DP-4). |
| R-3 | Startup runs two DB calls. With the database down, startup takes up to two connection timeouts. | `RbacStartupService` swallows non-cancellation errors, and the existing `HealthEndpointTests.GetHealth_DatabaseUnreachable_ReturnsServiceUnavailable` keeps passing. |
| R-4 | `IActionFilter` on the controller must run before `[ApiController]`'s automatic 400. | MVC runs a controller's own filter at `int.MinValue` order, before `ModelStateInvalidFilter` (-2000). `RbacAuditTests` asserts the line for a malformed body. |
| R-5 | The tests share one database per class, and the last-admin tests depend on a single admin. | Use unique names (`RbacTestKit.UniqueName`), and keep the "one admin" rule inside those classes. |
| R-6 | Coverage was below 80% before this task (OQ-1). | Measure in the final step. If needed, report the gap with numbers instead of adding unrelated tests silently. |
| R-7 | The `UserRoles.UserId` → `Users` **Restrict** relationship blocks a future hard delete of users. | Users are soft-deleted (`UserStatus.Deleted`). A future hard delete must remove the role links first. |
