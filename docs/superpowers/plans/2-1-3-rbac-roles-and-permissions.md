# 2.1.3 RBAC: roles and permissions (plan)

Spec: [../specs/2-1-3-rbac-roles-and-permissions.md](../specs/2-1-3-rbac-roles-and-permissions.md)

**Goal.** Add role-based access control as the spec describes it:

- a central `[RequirePermission]` check with a versioned in-memory snapshot (401/403/503);
- the `/admin/rbac` API for roles, permissions, grants and user roles;
- the one-time bootstrap;
- the `user` role on activation;
- audit, OpenAPI and tests.

Business endpoints are out of scope (spec section 1).

**Steps**

1. RBAC schema and migration
2. Policy model, names, cache and audit (pure Application code)
3. Repositories, options and bootstrap
4. Access check, readiness and startup
5. Role admin API
6. Permission admin API
7. Grant admin API
8. User role admin API
9. `user` role on activation
10. Audit coverage, documentation and final verification

**Conventions for every step**

- Paths, names and signatures come from the spec. Section references below (for example "§8.1") point to the spec.
- `IRbacAdminService`, `RbacAdminService`, `RbacAdminController`, `docs/openapi.yaml` and `ErrorResponses` grow step by step. Each step adds only the members the spec defines for its feature (§8.2, §8.6).
- Commands run from the repository root. `dotnet test` needs Docker running. If Docker is unavailable, stop and report it; do not skip verification.
- "Baseline green" means both of these pass:
  - `dotnet build FEDept.BackendCourse.GroupA1.Api.Template.sln`
  - `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln`
- "Format clean" means `dotnet format FEDept.BackendCourse.GroupA1.Api.Template.sln --verify-no-changes` exits 0.
- "OpenAPI lint clean" means `npx --yes @redocly/cli@latest lint docs/openapi.yaml --extends=minimal` reports no error that was not there before the step. Run it once before step 5 to record the baseline.
- Each test class gets its own database (`IClassFixture<RegistrationTestFactory>`), and xUnit runs the tests of one class one after another. A test that needs an empty RBAC configuration while other tests in its class bootstrap creates its own `RegistrationTestFactory` inside the test: `await using var app = new RegistrationTestFactory(); await app.InitializeAsync();`.

---

## Step 1: RBAC schema and migration

**Goal.** The seven RBAC tables exist with the keys, constraints, indexes and delete behaviors from §7.2. The policy state row is seeded with version 0.

**Depends on.** Nothing.

**Files**

- Created:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Models/Entities/Role.cs`, `Permission.cs`, `PermissionAction.cs`, `Grant.cs`, `GrantAction.cs`, `UserRole.cs`, `RbacPolicyState.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure/Persistence/EntityTypeConfiguration/Rbac/RoleConfiguration.cs`, `PermissionConfiguration.cs`, `PermissionActionConfiguration.cs`, `GrantConfiguration.cs`, `GrantActionConfiguration.cs`, `UserRoleConfiguration.cs`, `RbacPolicyStateConfiguration.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure/Migrations/<timestamp>_Rbac.cs` and `<timestamp>_Rbac.Designer.cs` (generated)
- Modified:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure/Persistence/AppDbContext.DbSets.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure/Migrations/AppDbContextModelSnapshot.cs` (generated)
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/MigrationTests.cs`

**Spec references.** §7.1 Entities, §7.2 Mapping, A-1.

**Work items**

1. Add the seven entity classes exactly as in §7.1.
2. Add one `IEntityTypeConfiguration<T>` per entity with the keys, lengths, unique indexes, plain indexes, Cascade/Restrict relationships and the `HasData` seed from §7.2. Use Fluent API only.
3. Add the `DbSet`s `Roles`, `Permissions`, `PermissionActions`, `Grants`, `GrantActions`, `UserRoles` and `RbacPolicyStates`.
4. Generate the migration: `dotnet ef migrations add Rbac --project src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure --startup-project src/FEDept.BackendCourse.GroupA1.Api.Template`.
5. In `MigrationTests`, add three tests:
   - `Rbac_Tables_Exist_And_PolicyStateSeeded`: `RbacPolicyStates` has a single row with `Id = 1` and `Version = 0`.
   - `Roles_RejectDuplicateName`: a second `Role` with the same `Name` throws `DbUpdateException` with an inner `PostgresException` whose `SqlState` is `UniqueViolation`.
   - `Roles_InUse_CannotBeDeletedByCascade`: deleting a `Role` that has a `UserRoles` row throws with `SqlState` `ForeignKeyViolation`.

**Acceptance criteria**

- 1.1 The migration `Up` creates the seven tables, every index and unique index listed in §7.2, and the seed row. Check: read the generated migration file. (AC-23, NFR-2)
- 1.2 `dotnet ef migrations has-pending-model-changes --project src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure --startup-project src/FEDept.BackendCourse.GroupA1.Api.Template` reports no changes. (AC-24, NFR-6)
- 1.3 `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --filter "FullyQualifiedName~MigrationTests"` passes, including the three new tests. (AC-23)
- 1.4 Baseline green and format clean. Every existing test still passes. (AC-24)

---

## Step 2: Policy model, names, cache and audit

**Goal.** The pure RBAC logic exists and is unit-tested:

- the access decision rule (`RbacPolicySnapshot.Allows`);
- integrity checks;
- name normalization;
- the atomic snapshot cache;
- the audit lines.

**Depends on.** Step 1 (entities).

**Files**

- Created:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Models/RbacPolicySnapshot.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Models/AccessDecision.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Rbac/RbacNames.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Rbac/RbacCatalog.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Rbac/RbacPolicyCache.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Audit/RbacAudit.cs`
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/RbacNamesTests.cs`
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/RbacPolicySnapshotTests.cs`
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/RbacPolicyCacheTests.cs`
- Modified:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/DependencyInjection.cs` (register `RbacAudit` and `RbacPolicyCache` as singletons)

**Spec references.** §7.3 Snapshot, §7.4 (`AccessDecision`), §7.5 Validation rules, §7.6 Constants, §8.3 Policy cache, §8.4 Audit.

**Work items**

1. `RbacNames.TryNormalize` / `NormalizeDescription` and their constants, per §7.5.
2. `RbacCatalog` constants, per §7.6.
3. `RbacPolicySnapshot.Create`: integrity rules, expansion of all-actions grants, frozen collections. `RbacPolicySnapshot.Allows`. Both per §7.3.
4. `AccessDecision` enum.
5. `RbacAudit` with all six methods, levels and field names from §8.4.
6. `RbacPolicyCache.GetAsync`, per §8.3: lock-free fast path, a `SemaphoreSlim` re-check, `Volatile` publish, clear on failure, audit calls.
7. Unit tests:
   - `RbacNamesTests`:
     - `"  Admin "` → `admin`; a 64-character name is valid and 65 characters is invalid;
     - names starting with a digit and names containing `@` or spaces are rejected; null is rejected;
     - `""` and `"   "` descriptions become `null`.
   - `RbacPolicySnapshotTests`:
     - `Allows_WhenOneOfSeveralRolesGrantsAction`;
     - `Denies_UserWithoutRoles`, `Denies_UnknownPermission`, `Denies_UnknownAction`;
     - `AllActionsGrant_AllowsEveryActionOfPermission`;
     - `AllActionsGrant_IncludesActionAddedLater` (build two snapshots, the second with one more action);
     - `ExplicitGrant_AllowsOnlyListedActions`;
     - `Create_Throws_WhenGrantActionBelongsToOtherPermission`, `Create_Throws_WhenAllActionsHasRows`, `Create_Throws_WhenExplicitGrantHasNoRows`, `Create_Throws_WhenGrantPermissionMissing`.
   - `RbacPolicyCacheTests`:
     - `ReusesSnapshot_WhenVersionCurrent` (the loader is called once);
     - `Reloads_WhenDatabaseVersionNewer`;
     - `FailedLoad_ClearsSnapshotAndReturnsNull_ThenRetries`;
     - `ConcurrentCallers_LoadOnce`.
   - The cache tests create `RbacAudit` with `NullLogger<RbacAudit>.Instance`.

**Acceptance criteria**

- 2.1 `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --filter "FullyQualifiedName~Tests.Rbac.RbacPolicySnapshotTests"` passes. This proves the union of roles, all actions versus individual actions, and default deny. (AC-1, AC-2, AC-4, AC-20; FR-2)
- 2.2 `dotnet test ... --filter "FullyQualifiedName~Tests.Rbac.RbacPolicyCacheTests"` passes. A failed load returns `null` and is never served from the old snapshot. (AC-5; FR-5, FR-6)
- 2.3 `dotnet test ... --filter "FullyQualifiedName~Tests.Rbac.RbacNamesTests"` passes. (AC-17; FR-8 rules)
- 2.4 `RbacAudit` has no parameter that can carry a description, a request body or a token. Check: read the method signatures against §8.4. (AC-18; NFR-5)
- 2.5 Application still has no EF, Npgsql or other non-allowed package. Check: `grep -n PackageReference src/FEDept.BackendCourse.GroupA1.Api.Template.Application/*.csproj` lists only BCrypt and `Microsoft.Extensions.*`. (NFR-6)
- 2.6 Baseline green and format clean. (AC-24)

---

## Step 3: Repositories, options and bootstrap

**Goal.** Bootstrap can be called through `IRbacBootstrapService` and behaves as FR-15 says. All RBAC repositories exist with their final contracts. `RBAC_BOOTSTRAP_ADMIN_USER_ID` is read and validated.

**Depends on.** Steps 1 and 2.

**Files**

- Created:
  - In `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Repositories/`: `IRoleRepository.cs`, `IPermissionRepository.cs`, `IGrantRepository.cs`, `IUserRoleRepository.cs`, `IRbacPolicyRepository.cs`
  - In `src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure/Repositories/`: `RoleRepository.cs`, `PermissionRepository.cs`, `GrantRepository.cs`, `UserRoleRepository.cs`, `RbacPolicyRepository.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Models/RbacOptions.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Models/RbacBootstrapResult.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/IRbacBootstrapService.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/RbacBootstrapService.cs`
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/BootstrapTests.cs`
- Modified:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure/DependencyInjection.cs` (five repositories, scoped)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/DependencyInjection.cs` (`RbacOptions` with validation and `ValidateOnStart`; `IRbacBootstrapService` scoped)
  - `.env.example` (an optional `RBAC_BOOTSTRAP_ADMIN_USER_ID=` entry with a one-line comment)

**Spec references.** §8.1 Repositories, §8.2 (`RbacBootstrapService`), §7.4 (`RbacOptions`, `RbacBootstrapResult`), §8.7 Configuration, DP-3, DP-4, DP-6, A-2, A-3, A-4.

**Work items**

1. Repository interfaces exactly as in §8.1, and EF implementations:
   - `LockVersionAsync` uses `FromSqlInterpolated` with `FOR UPDATE`, like `UserRepository.LockAsync`.
   - `IncrementVersionAsync` uses one `UPDATE ... RETURNING` or `ExecuteUpdate`.
   - `LoadSnapshotAsync` reads in its own `IsolationLevel.RepeatableRead` transaction and calls `RbacPolicySnapshot.Create`.
   - `AnyUserHasPermissionAsync` implements the semantics in §8.1.
   - `AssignIfMissingAsync` and `AssignToActiveUsersWithoutRolesAsync` use set-based SQL.
2. `RbacOptions` and its registration, per §8.7.
3. `RbacBootstrapService.BootstrapAsync`, per §8.2: lock, empty check, catalog, admin link, users without roles, version, commit, audit.
4. `BootstrapTests` (`IClassFixture<RegistrationTestFactory>`). Only the first test below writes to the class database.
   - `Bootstrap_Lifecycle_SkipsThenCompletesThenIsNotNeeded`. One ordered test, calling `IRbacBootstrapService` from a DI scope:
     1. Create an admin candidate, an active user without roles, and a pending user.
     2. `BootstrapAsync(null)` returns `NoAdminConfigured`. `Roles`, `Permissions` and `UserRoles` stay empty, and the version is 0.
     3. `BootstrapAsync(Guid.NewGuid())` returns `AdminNotFound` and still writes nothing.
     4. `BootstrapAsync(candidate)` returns `Completed`:
        - permissions, actions, roles and grants match FR-15 exactly;
        - `admin` has an explicit `rbac` grant with `[manage]` and an all-actions `users` grant;
        - `user` has `users` with `[delete, read, update]`;
        - the candidate holds only `admin`, the active user holds `user`, and the pending user holds nothing;
        - the version is 1.
     5. `BootstrapAsync(candidate)` again returns `NotNeeded`. The links and the version are unchanged.
   - `Startup_InvalidBootstrapAdminId_FailsWithOptionsValidation`. `factory.WithSettings({ "RBAC_BOOTSTRAP_ADMIN_USER_ID": "not-a-guid" })`; creating a client throws `OptionsValidationException`.

**Acceptance criteria**

- 3.1 `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --filter "FullyQualifiedName~Tests.Rbac.BootstrapTests"` passes. That covers the catalog, the role assignments, the idempotence, both skips and the invalid GUID. (AC-15; FR-15)
- 3.2 After a completed bootstrap, `RbacPolicyStates.Version` is 1. After a repeat run it is still 1, as asserted in steps 4 and 5 of `Bootstrap_Lifecycle_SkipsThenCompletesThenIsNotNeeded`. (AC-12, AC-15)
- 3.3 No controller and no route calls `IRbacBootstrapService`. Check: `grep -rn "IRbacBootstrapService" src/FEDept.BackendCourse.GroupA1.Api.Template/Controllers` finds nothing. (AC-15)
- 3.4 No repository interface returns `IQueryable`, `DbContext` or an EF type. Check: `grep -n "IQueryable\|DbContext\|EntityFrameworkCore" src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Repositories/*.cs` finds nothing. (NFR-6)
- 3.5 Baseline green and format clean. Existing tests are unaffected: every existing test factory starts with no admin id, and nothing calls bootstrap yet. (AC-24)

---

## Step 4: Access check, readiness and startup

**Goal.** `[RequirePermission]` protects endpoints end to end:

- 401 when there is no session;
- 403 for a missing grant, before any resource lookup;
- 503 when the policy is unavailable.

The policy loads at startup, `/health` reflects readiness, and changes apply on the next request. Public endpoints are marked explicitly, and the convention test guards the rule.

**Depends on.** Steps 2 and 3.

**Files**

- Created:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/IRbacAuthorizer.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/RbacAuthorizer.cs`
  - In `src/FEDept.BackendCourse.GroupA1.Api.Template/Authorization/`: `RequirePermissionAttribute.cs`, `PermissionRequirement.cs`, `PermissionAuthorizationHandler.cs`, `RbacAuthorizationResultHandler.cs`, `RbacPolicyHealthCheck.cs`, `RbacStartupService.cs`
  - In `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/`: `RbacTestKit.cs`, `RbacProtectedTestController.cs`, `AccessCheckTests.cs`, `PolicyConsistencyTests.cs`, `EndpointAccessConventionTests.cs`
- Modified:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/DependencyInjection.cs` (`IRbacAuthorizer` scoped)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/DependencyInjection.cs` (authorization handler, result handler, `AddCheck<RbacPolicyHealthCheck>("rbac")`, `AddHostedService<RbacStartupService>()`)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Contracts/ErrorResponse.cs` (`ErrorResponses.Forbidden`)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Controllers/RegistrationController.cs` and `LoginController.cs` (`[AllowAnonymous]` on the class)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Program.cs` (`.AllowAnonymous()` on `MapOpenApi` and `MapHealthChecks`)
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/BootstrapTests.cs` (one startup test)

**Spec references.** §5 Access check flow, Startup flow and Snapshot states; §8.2 (`IRbacAuthorizer`); §8.5 Api authorization; §8.6 (`ErrorResponses.Forbidden`); §8.7 (`AddApi`, `Program.cs`, controllers); §9; §10 (`RbacTestKit`, `RbacProtectedTestController`); DP-1, DP-2, A-6.

**Work items**

1. `RbacAuthorizer`: version, then `RbacPolicyCache.GetAsync(version, LoadSnapshotAsync)`, then user role ids, then `Allows`. Any exception except cancellation gives `Unavailable`. `IsPolicyAvailableAsync` runs the first two parts only.
2. The six `Authorization/` classes, per §8.5. The result handler writes `ErrorResponses.Forbidden` with 403, or `ErrorResponses.ServiceUnavailable` with 503 when a failure reason is `"unavailable"`.
3. The DI and pipeline changes in §8.7 for `AddApi`, `Program.cs` and the two controllers.
4. Test helpers `RbacTestKit` and `RbacProtectedTestController`, per §10.
5. `AccessCheckTests` (one shared factory; the admin is bootstrapped through `RbacTestKit.EnsureAdminAsync`):
   - `NoCookie_Returns401_AndHandlerNotCalled`.
   - `NoGrant_Returns403WithStandardBody_AndHandlerNotCalled`. The body is exactly `{"code":"forbidden","message":...}` and `Calls` is unchanged.
   - `NoGrant_UnknownUserId_Returns403Not404`.
   - `SecondRoleGrants_Allows`. A user has a role without the grant and the `user` role; `GET /test/rbac/users/{own id}` returns 200.
   - `AllowedUnknownUserId_Returns404`. The handler runs only after the check.
   - `AllActionsGrant_AllowsList`. An `admin` holder gets 200 on `GET /test/rbac/users`.
   - `UserRoleWithoutList_Returns403OnList`.
   - `UserWithoutRoles_Returns403`.
6. `PolicyConsistencyTests`:
   - `Health_IsHealthy_AfterStartup`.
   - `DirectPolicyChangeWithVersionBump_AppliesToNextRequestWithSameCookie`. Insert a grant through `AppDbContext`, increment the version in the same transaction, and reuse the same cookie: 403 becomes 200.
   - `InconsistentPolicy_Returns503_AndHandlerNotCalled_ThenRecovers`. Point a `GrantActions` row at another permission's action and bump the version: the response is 503 and `Calls` is unchanged. Restore the row and bump again: the response is 200.
7. `EndpointAccessConventionTests.EveryEndpoint_IsPublicOrRequiresPermission`. Enumerate `EndpointDataSource.Endpoints` from `factory.Services` and skip endpoints whose `ControllerActionDescriptor` belongs to the test assembly. Assert `IAllowAnonymous` metadata, or `IAuthorizationRequirementData` that yields a `PermissionRequirement`.
8. `BootstrapTests` addition: `Startup_WithoutEnvVar_StaysEmpty_ThenWithEnvVar_Bootstraps`. It uses its own `RegistrationTestFactory`, created inside the test, so the database is empty.
   1. Start the app with no variable: `/health` is `Healthy` and `Roles` is empty.
   2. Create an active user through `AuthTestKit.CreateUserAsync`.
   3. Start `app.WithSettings({ "RBAC_BOOTSTRAP_ADMIN_USER_ID": id })` and send any request so the host starts. The user now holds `admin`, and the version is 1.

**Acceptance criteria**

- 4.1 `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --filter "FullyQualifiedName~Tests.Rbac.AccessCheckTests"` passes. (AC-1, AC-2, AC-3, AC-4; FR-1-FR-4)
- 4.2 `dotnet test ... --filter "FullyQualifiedName~Tests.Rbac.PolicyConsistencyTests"` passes. (AC-5, AC-6, AC-7; FR-5, FR-6, FR-7, FR-17)
- 4.3 `dotnet test ... --filter "FullyQualifiedName~HealthEndpointTests"` still passes. `/health` returns `Healthy` normally and `Unhealthy` with the database unreachable, and the app still starts in that case. (AC-6; R-3)
- 4.4 `dotnet test ... --filter "FullyQualifiedName~Tests.Rbac.EndpointAccessConventionTests"` passes. (AC-21; NFR-1)
- 4.5 `dotnet test ... --filter "FullyQualifiedName~Tests.Rbac.BootstrapTests"` passes, including the startup test. (AC-15, AC-6)
- 4.6 The existing authentication tests pass unchanged, so the `[AllowAnonymous]` marks changed no behavior: `dotnet test ... --filter "FullyQualifiedName~Tests.Auth|FullyQualifiedName~Tests.Registration"`. (NFR-1, NFR-6)
- 4.7 No singleton takes a scoped dependency. Check: the app starts in the test host with `ValidateOnBuild`/`ValidateScopes` on; any test run proves it. (NFR-6)
- 4.8 Baseline green and format clean. (AC-24)

---

## Step 5: Role admin API

**Goal.** The role endpoints work with the full rule set. The shared admin transaction flow and the admin controller exist. CORS allows PUT and DELETE.

**Depends on.** Step 4.

**Files**

- Created:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Models/RbacResult.cs` (with `RbacConflict`)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Models/RoleDetails.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/IRbacAdminService.cs` (role members)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/RbacAdminService.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Controllers/RbacAdminController.cs` (role actions, `IActionFilter`, result mapping)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Contracts/RoleRequest.cs`
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/RoleAdminTests.cs`
- Modified:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/DependencyInjection.cs` (`IRbacAdminService` scoped)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Contracts/ErrorResponse.cs` (`NotFound`, `NameTaken`, `GrantExists`, `InUse`, `ActionInUse`, `LastAdmin`)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/DependencyInjection.cs` (CORS `WithMethods("GET", "POST", "PUT", "DELETE")`)
  - `docs/openapi.yaml`:
    - tag `Rbac` and the four role operations;
    - `RoleRequest` and `RoleDetails` schemas;
    - `Forbidden`, `NotFound`, `RbacConflict` and `RbacBadRequest` responses;
    - the `ErrorResponse.code` enum;
    - the `accessCookie` description.

**Spec references.** §5 Admin change flow; §7.4 (`RbacResult`, `RoleDetails`); §7.5; §8.2 (role members, behavior table rows for roles); §8.4 (`AdminOperation`, `PolicyVersionChanged`); §8.6; §8.7 (CORS, OpenAPI); §9; DP-4, DP-5, A-9, A-10.

**Work items**

1. `RbacResult<T>`, `RbacConflict` and `RoleDetails`, per §7.4.
2. `RbacAdminService`:
   - the shared admin change flow from §5: lock, `SaveChangesAsync`, a unique-violation mapping, the `LastAdmin` check, increment, commit, rollback with `DiscardChanges` on rejection, and audit on every outcome;
   - `ListRolesAsync`, `CreateRoleAsync`, `ReplaceRoleAsync` and `DeleteRoleAsync`, per the §8.2 table.
3. `RbacAdminController`:
   - the class attributes from §8.6, the actor from `sub`, and `OnActionExecuting` audit for invalid `ModelState`;
   - the four role actions;
   - mapping of `RbacResult` to 200/201/204/400/404/409.
4. `RoleRequest`, the `ErrorResponses` entries from §8.6, and the CORS methods.
5. The OpenAPI additions listed under Files.
6. `RoleAdminTests`:
   - `Create_NormalizesName_Returns201WithRepresentation`: `"  Support.Team "` becomes `support.team`, `description: "  "` becomes `null`, and the body has exactly `id`, `name`, `description`, `createdAt` and `updatedAt`.
   - `Create_InvalidName_Returns400`: `""`, `"1abc"`, `"a b"` and a 65-character name.
   - `Create_DescriptionOver500_Returns400`.
   - `Create_DuplicateName_Returns409NameTaken_VersionUnchanged`.
   - `List_Returns200SortedByName`.
   - `Replace_Returns200_UpdatesFields`; `Replace_UnknownId_Returns404`; `Replace_ToTakenName_Returns409`.
   - `Delete_Unused_Returns204`; `Delete_WithUsersOrGrants_Returns409InUse` (the bootstrap `user` role is in use).
   - `Admin_InvalidGuidInPath_Returns400`; `Admin_MalformedJson_Returns400`.
   - `NonAdmin_Returns403_EvenForUnknownId`; `NoCookie_Returns401`.
   - `EachSuccessfulChange_IncrementsVersionByOne`.
   - `Preflight_PutAndDeleteFromFrontendOrigin_AreAllowed`: `WithSettings({ "Frontend:Origin": "https://app.example.test" })` and an `OPTIONS` request with `Access-Control-Request-Method: PUT`, then `DELETE`.

**Acceptance criteria**

- 5.1 `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --filter "FullyQualifiedName~Tests.Rbac.RoleAdminTests"` passes. (AC-8, AC-12, AC-14, AC-17, AC-19, AC-22; FR-8, FR-12, FR-14, FR-18)
- 5.2 `docs/openapi.yaml` parses as YAML and contains the four role operations, each with `security: [accessCookie: []]` and the 400/401/403/404/409/503 responses that apply. Check: OpenAPI lint clean, and the four paths are present. (AC-22)
- 5.3 Baseline green and format clean. (AC-24)

---

## Step 6: Permission admin API

**Goal.** The permission endpoints work: the action set rules, the action-in-use conflict, all-actions grants following the set, and the last-admin protection.

**Depends on.** Step 5.

**Files**

- Created:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Models/PermissionDetails.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Contracts/PermissionRequest.cs`
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/PermissionAdminTests.cs`
- Modified:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/IRbacAdminService.cs` (permission members)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/RbacAdminService.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Controllers/RbacAdminController.cs` (four permission actions)
  - `docs/openapi.yaml` (permission operations, `PermissionRequest` and `PermissionDetails` schemas)

**Spec references.** §7.4 (`PermissionDetails`), §7.5 (actions), §8.2 (permission members and table rows), §8.6, §9.

**Work items**

1. `PermissionDetails` and `PermissionRequest`.
2. `RbacAdminService` permission methods:
   - action validation: 1-64 items, normalized, no repeats;
   - replace by diff: kept actions keep their ids, removed ones are checked with `AnyExplicitlyGrantedAsync`, new ones are added;
   - delete only without grants.
3. Controller actions and OpenAPI entries.
4. `PermissionAdminTests`:
   - `Create_Returns201_WithNormalizedSortedActions`.
   - `Create_EmptyActions_Returns400`; `Create_65Actions_Returns400`; `Create_RepeatedActionAfterNormalization_Returns400` (`["Read", "read"]`); `Create_DuplicateName_Returns409`.
   - `Replace_RemovingExplicitlyGrantedAction_Returns409ActionInUse_DataAndVersionUnchanged`.
   - `Replace_RemovingActionUnderAllActionsGrantOnly_Succeeds`.
   - `Replace_AddedAction_IsAllowedForAllActionsGrantOnly`. A test permission has two test roles: one with an all-actions grant and one with an explicit grant. Add the action `export` through `PUT`. `IRbacAuthorizer.AuthorizeAsync(userId, permission, "export")` from a DI scope then returns `Allowed` for a holder of the first role and `Denied` for a holder of the second. A direct call is used because no test endpoint declares this action.
   - `Replace_RenamingRbacPermission_Returns409LastAdmin_VersionUnchanged`.
   - `Delete_WithGrant_Returns409InUse`; `Delete_Unused_Returns204`; `Replace_UnknownId_Returns404`.

**Acceptance criteria**

- 6.1 `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --filter "FullyQualifiedName~Tests.Rbac.PermissionAdminTests"` passes. (AC-4, AC-9, AC-12, AC-13, AC-17; FR-9, FR-12, FR-13, FR-18)
- 6.2 The OpenAPI permission operations are present, and the file is OpenAPI lint clean. (AC-22)
- 6.3 Baseline green and format clean. (AC-24)

---

## Step 7: Grant admin API

**Goal.** The grant endpoints work: the all-actions versus explicit representation, one grant per pair, actions limited to the permission, the last-admin protection with rollback, and the dynamic update end to end.

**Depends on.** Step 6.

**Files**

- Created:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Models/GrantDetails.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Contracts/GrantRequest.cs`
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/GrantAdminTests.cs`
- Modified:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/IRbacAdminService.cs` (grant members)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/RbacAdminService.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Controllers/RbacAdminController.cs` (four grant actions)
  - `docs/openapi.yaml` (grant operations, `GrantRequest` and `GrantDetails` schemas)

**Spec references.** §7.4 (`GrantDetails`), §7.5 (grant actions), §8.2 (grant members and table rows), §8.6, §9.

**Work items**

1. `GrantDetails` and `GrantRequest`.
2. `RbacAdminService` grant methods:
   - validate actions (format, repeats, membership in the permission);
   - 404 for a missing role, permission or grant;
   - `AllActions = actions is null or empty`;
   - replace all fields and actions;
   - map a unique violation to `GrantExists`;
   - run the `LastAdmin` check.
3. Controller actions and OpenAPI entries.
4. `GrantAdminTests`:
   - `Create_WithoutActions_ReturnsAllActionsTrueAndEmptyArray`; `Create_WithEmptyArray_ReturnsAllActionsTrue`.
   - `Create_WithActions_ReturnsAllActionsFalseAndSortedActions`.
   - `Create_ActionNotInPermission_Returns400`; `Create_RepeatedAction_Returns400`.
   - `Create_DuplicatePair_Returns409GrantExists`.
   - `Create_UnknownRoleOrPermission_Returns404`.
   - `Replace_ChangesActions_Returns200`; `Replace_UnknownGrant_Returns404`.
   - `Delete_AdminRbacGrant_Returns409LastAdmin_GrantAndVersionUnchanged`. This is the rollback case.
   - `Delete_Other_Returns204`.
   - `DynamicUpdate_GrantApplies_ToSameCookieWithoutRestart`. A user without `users@list` gets 403 on `GET /test/rbac/users`. The admin then creates a role, grants it `users[list]` and assigns it through a direct `UserRoles` insert, because user role endpoints come in step 8. The same cookie then gets 200.

**Acceptance criteria**

- 7.1 `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --filter "FullyQualifiedName~Tests.Rbac.GrantAdminTests"` passes. (AC-4, AC-7, AC-10, AC-12, AC-13, AC-17, AC-20; FR-10, FR-12, FR-13, FR-17, FR-18)
- 7.2 The OpenAPI grant operations are present, and the file is OpenAPI lint clean. (AC-22)
- 7.3 Baseline green and format clean. (AC-24)

---

## Step 8: User role admin API

**Goal.** An administrator can read and fully replace a user's roles. An empty list removes every role. The last-admin rule holds.

**Depends on.** Step 7.

**Files**

- Created:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Models/UserRolesDetails.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Contracts/UserRolesRequest.cs`
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/UserRoleAdminTests.cs`
- Modified:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/IRbacAdminService.cs` (user role members)
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/RbacAdminService.cs`
  - `src/FEDept.BackendCourse.GroupA1.Api.Template/Controllers/RbacAdminController.cs` (`GetUserRoles`, `ReplaceUserRoles`)
  - `docs/openapi.yaml` (two user role operations, `UserRolesRequest` and `UserRolesDetails` schemas)

**Spec references.** §7.4 (`UserRolesDetails`), §8.2 (user role members and table rows), §8.6, §9.

**Work items**

1. `UserRolesDetails` and `UserRolesRequest`.
2. `GetUserRolesAsync`: 404 for an unknown user, audited. `ReplaceUserRolesAsync`:
   - repeated ids give 400;
   - an unknown user or role gives 404 (via `IUserRepository.FindByIdAsync` and `CountExistingAsync`);
   - `IUserRoleRepository.ReplaceAsync`, then the shared flow with the `LastAdmin` check.
3. Controller actions and OpenAPI entries.
4. `UserRoleAdminTests`. This class grants `rbac@manage` to nobody except the bootstrap admin (spec §10).
   - `Get_ReturnsUserIdAndSortedRoleIds_AndNoProfileFields`. The body has exactly `userId` and `roleIds`.
   - `Get_UnknownUser_Returns404`.
   - `Replace_SetsRoles_Returns200_IncrementsVersion`.
   - `Replace_EmptyList_RemovesAllRoles_ProtectedCallsReturn403`.
   - `Replace_RepeatedRoleId_Returns400`; `Replace_UnknownRole_Returns404`; `Replace_UnknownUser_Returns404`.
   - `Replace_RemovingLastAdminRole_Returns409LastAdmin_LinksAndVersionUnchanged`.

**Acceptance criteria**

- 8.1 `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --filter "FullyQualifiedName~Tests.Rbac.UserRoleAdminTests"` passes. (AC-11, AC-12, AC-13, AC-17, AC-19, AC-20; FR-11, FR-12, FR-13, FR-18, FR-20)
- 8.2 `docs/openapi.yaml` now contains all 14 admin operations, and it is OpenAPI lint clean. (AC-22)
- 8.3 Baseline green and format clean. (AC-24)

---

## Step 9: `user` role on activation

**Goal.** Registration assigns the `user` role in the same transaction that makes the user `active`. Pending users have no role.

**Depends on.** Steps 3 and 4 (`IUserRoleRepository`, `RbacTestKit`, `RbacProtectedTestController`). It does not need steps 5-8, so it may run earlier.

**Files**

- Created:
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/DefaultRoleTests.cs`
- Modified:
  - `src/FEDept.BackendCourse.GroupA1.Api.Template.Application/Services/RegistrationService.cs`

**Spec references.** §8.2 (`RegistrationService` change), FR-16, A-7, A-8, DP-1.

**Work items**

1. Inject `IUserRoleRepository`. Call `AssignIfMissingAsync(user.Id, RbacCatalog.UserRole, ct)`:
   - in `ActivateAsync`, after a successful `TryActivateAsync` and before `SaveChangesAsync`/commit;
   - in `RegisterAsync`, after `SaveChangesAsync` when the user is created `Active`, before commit.
2. Replace the comment `// shortcut: assign user role here once RBAC module exists` with the call.
3. `DefaultRoleTests`:
   - `OtpConfirmation_AssignsUserRole`. Bootstrap, register through `/auth/register`, then confirm with the captured OTP; `UserRoles` holds `user`. Use the existing registration test pattern with a capturing `IEmailSender`.
   - `PendingUser_HasNoRole`.
   - `RegistrationWithConfirmationDisabled_AssignsUserRole`, using `WithSettings({ "Registration:ConfirmationEnabled": "false" })`.
   - `Activation_WithoutUserRole_StillSucceeds`. It uses its own `RegistrationTestFactory`, created inside the test, so no bootstrap has run. The confirmation returns success and the user has no roles.
   - `ActivatedUser_CanReadOwnProfileEndpoint`. After sign-in, `GET /test/rbac/users/{own id}` returns 200 (source 1.2 (7)).

**Acceptance criteria**

- 9.1 `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --filter "FullyQualifiedName~Tests.Rbac.DefaultRoleTests"` passes. (AC-16, AC-20; FR-16)
- 9.2 The registration tests pass unchanged: `dotnet test ... --filter "FullyQualifiedName~Tests.Registration"`. (NFR-6)
- 9.3 The role insert runs inside the activation transaction. Check: in `RegistrationService`, the `AssignIfMissingAsync` calls sit between `BeginTransactionAsync` and `CommitAsync`. Code review against §8.2. (AC-16)
- 9.4 Baseline green and format clean. (AC-24)

---

## Step 10: Audit coverage, documentation and final verification

**Goal.** Every audit event is proven with its fields and without secrets. `CLAUDE.md` describes the new folders. Coverage is measured, and the full verification passes.

**Depends on.** Steps 1-9.

**Files**

- Created:
  - `tests/FEDept.BackendCourse.GroupA1.Api.Template.Tests/Rbac/RbacAuditTests.cs`
- Modified:
  - `CLAUDE.md`

**Spec references.** §8.4 Audit, §9, §10 (coverage), NFR-4, NFR-5, NFR-6.

**Work items**

1. `RbacAuditTests` uses `CapturingLoggerProvider` through `WithWebHostBuilder`/`ConfigureLogging`, like `AuthAuditTests`. Each test asserts one event and its fields:
   - `RoleCreate_LogsAdminOperationSuccess_WithActorEntityVersion`;
   - `PermissionReplace_LogsAdminOperation`;
   - `GrantDelete_LogsAdminOperation`;
   - `UserRolesReplace_LogsAdminOperation`;
   - `RejectedAdmin_400_404_409_AreLogged`, where the 400 case includes the model-binding path (malformed JSON);
   - `NonAdmin_403_LogsAccessRejectedDenied_WithPermissionActionOperation`;
   - `UnavailablePolicy_LogsAccessRejectedUnavailable_AndSnapshotReloadFailed`;
   - `SuccessfulChange_LogsPolicyVersionChanged_AndNextRequestLogsSnapshotReloaded`;
   - `NoSecrets_DescriptionOrBody_InAnyLine`. Send a role with description `"secret-description-marker"`, then assert that no captured line contains the marker, `access_token`, the cookie value or the JWT.
2. `CLAUDE.md` Architecture section. Add or fix one line each for:
   - Application `Rbac/` (names, catalog, policy cache), plus the RBAC services, repositories, models and `RbacAudit` in the existing lines;
   - Infrastructure `Persistence/EntityTypeConfiguration/Rbac/` and the RBAC repositories;
   - Api `Authorization/` (permission attribute, handler, result handler, health check, startup service) and `RbacAdminController`;
   - the tests' `Rbac/` folder;
   - the lifetimes: `RbacPolicyCache` and `RbacAudit` are singletons, and the RBAC services and repositories are scoped.
3. Measure coverage:
   - `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --collect:"XPlat Code Coverage" --results-directory ./TestResults`
   - then `grep -o 'line-rate="[0-9.]*"' TestResults/*/coverage.cobertura.xml | head -1`.
   - Delete `TestResults/` afterwards; it must not be committed.
4. Full verification:
   - `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`, `has-pending-model-changes`;
   - the OpenAPI lint (OpenAPI lint clean).

**Acceptance criteria**

- 10.1 `dotnet test FEDept.BackendCourse.GroupA1.Api.Template.sln --filter "FullyQualifiedName~Tests.Rbac.RbacAuditTests"` passes. (AC-18; FR-19, NFR-5)
- 10.2 The coverage command reports `line-rate` ≥ 0.80. If it is lower, the step is not done. Record the number and report it to the user with the main uncovered classes, per R-6. (AC-20; NFR-4)
- 10.3 `CLAUDE.md` mentions `Rbac/` (Application and tests), `EntityTypeConfiguration/Rbac/`, `Authorization/` and `RbacAdminController`. Check: `grep -n "Rbac\|Authorization/" CLAUDE.md`. (AC-24; NFR-6)
- 10.4 All four commands in work item 4 succeed with exit code 0. (AC-24)
- 10.5 `git status` shows changes only to the paths in spec §6. (AC-24)

---

## Final acceptance

| AC (spec §11) | Proven by | Check |
| --- | --- | --- |
| AC-1 allowed operation runs | 2.1, 4.1 | `RbacPolicySnapshotTests`, `AccessCheckTests.SecondRoleGrants_Allows` |
| AC-2 403, handler not run, 403 not 404 | 2.1, 4.1 | `AccessCheckTests.NoGrant_*`, `UserWithoutRoles_Returns403` |
| AC-3 401 without session, no RBAC call | 4.1 | `AccessCheckTests.NoCookie_Returns401_AndHandlerNotCalled` |
| AC-4 all actions vs explicit | 2.1, 4.1, 6.1, 7.1 | snapshot tests, `AllActionsGrant_AllowsList`, `Replace_AddedAction_*`, grant representation tests |
| AC-5 503 on unavailable policy, recovery | 2.2, 4.2 | `RbacPolicyCacheTests`, `PolicyConsistencyTests.InconsistentPolicy_*` |
| AC-6 startup load and readiness | 4.2, 4.3, 4.5 | `Health_IsHealthy_AfterStartup`, `HealthEndpointTests`, startup bootstrap tests |
| AC-7 dynamic update, same cookie | 4.2, 7.1 | `DirectPolicyChangeWithVersionBump_*`, `DynamicUpdate_GrantApplies_*` |
| AC-8 roles API | 5.1 | `RoleAdminTests` |
| AC-9 permissions API | 6.1 | `PermissionAdminTests` |
| AC-10 grants API | 7.1 | `GrantAdminTests` |
| AC-11 user roles API | 8.1 | `UserRoleAdminTests` |
| AC-12 version +1, rollback keeps state | 3.2, 5.1, 6.1, 7.1, 8.1 | `EachSuccessfulChange_IncrementsVersionByOne`, every `*_VersionUnchanged` test |
| AC-13 last admin protected | 6.1, 7.1, 8.1 | `*_Returns409LastAdmin_*` tests |
| AC-14 admin requires `rbac@manage`, 404 after 403 | 5.1 | `NonAdmin_Returns403_EvenForUnknownId`, `NoCookie_Returns401` |
| AC-15 bootstrap | 3.1, 3.2, 3.3, 4.5 | `BootstrapTests`, grep for no endpoint |
| AC-16 `user` role on activation | 9.1, 9.3 | `DefaultRoleTests`, code review |
| AC-17 error codes | 2.3, 5.1, 6.1, 7.1, 8.1 | validation, 404 and 409 tests in each admin class |
| AC-18 audit and no secrets | 2.4, 10.1 | `RbacAuditTests` |
| AC-19 response fields only | 5.1, 8.1 | representation assertions in `RoleAdminTests`, `UserRoleAdminTests` |
| AC-20 required test coverage, ≥ 80% | 2.1, 7.1, 8.1, 9.1, 10.2 | named tests, coverlet `line-rate` |
| AC-21 public or permission-protected | 4.4 | `EndpointAccessConventionTests` |
| AC-22 OpenAPI and CORS | 5.1, 5.2, 6.2, 7.2, 8.2 | preflight test, Redocly lint, 14 operations present |
| AC-23 indexes and Restrict | 1.1, 1.3 | migration review, `MigrationTests` |
| AC-24 build, tests, format, model, `CLAUDE.md` | 1.2, 1.4, 4.8, 10.3, 10.4, 10.5 | commands in step 10 |

**Deliverables** (spec §3):

- [ ] Code in the Application, Infrastructure and Api projects (steps 1-9)
- [ ] EF Core migration `Rbac` (step 1)
- [ ] Tests under `tests/.../Rbac/` plus the `MigrationTests` additions (steps 1-10)
- [ ] `docs/openapi.yaml` with the 14 admin operations (steps 5-8)
- [ ] `.env.example` entry for `RBAC_BOOTSTRAP_ADMIN_USER_ID` (step 3)
- [ ] `CLAUDE.md` Architecture section updated (step 10)
- [ ] Coverage number recorded (step 10)
