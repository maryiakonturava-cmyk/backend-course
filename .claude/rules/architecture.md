# Architecture rules

- Application owns the contracts: repository, unit-of-work, token, limiter and email interfaces live in Application; Infrastructure implements them. Application must keep zero project references and no EF Core, Npgsql, MailKit, IdentityModel or caching packages. The allowed packages are the `Microsoft.Extensions.*.Abstractions`/`Options` ones and BCrypt; wrapping those buys nothing.
- No EF types in Application. When business logic needs a database behavior, give it a name in Application and implement it in Infrastructure:
  - duplicate rows: catch `UniqueConstraintViolationException` (thrown by `UnitOfWork`, keeping the `PostgresException` as inner so `DependencyFailureHandler` still sees it), never `DbUpdateException`;
  - transactions: `IUnitOfWork.BeginTransactionAsync` and `ITransaction`, never `Database.BeginTransaction`;
  - row locks: a repository method such as `LockAsync`/`LockByIdAsync` holding the `FOR UPDATE` SQL.
- Repositories return answers, not queries: expose intent methods (`IsActiveAsync`, `FindByEmailAsync`, `TryActivateAsync`), never `IQueryable` or the `DbContext`. Controllers, handlers and middleware go through a service or repository, never `AppDbContext` directly.
- Entity mapping goes in one `IEntityTypeConfiguration<T>` class per entity under `Infrastructure/Persistence/EntityTypeConfiguration/<Feature>/`, picked up by `ApplyConfigurationsFromAssembly`. Use Fluent API, not data annotations on entities.
- Migrations store CLR type names. Moving or renaming an entity changes strings in the snapshot and Designer files without changing the schema. After any move, run `dotnet ef migrations has-pending-model-changes --project src/FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure --startup-project src/FEDept.BackendCourse.GroupA1.Api.Template`; it must report no changes unless the schema change is intended.
- Non-entity data classes in Application (options, result types, token types) go in `Models/`; entities go in `Models/Entities/`. Interfaces stay in `Services/`, `Repositories/` or their feature folder. Do not create a folder or namespace named `Options`: `Application.Options` clashes with `Microsoft.Extensions.Options.Options`.
- A structural refactor must not change behavior: the existing tests are the safety net, and only `using` lines in tests should need to change.
