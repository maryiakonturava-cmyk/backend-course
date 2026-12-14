# Dependency injection rules

- Register services in the owning project's `DependencyInjection.cs` (`AddApplication`, `AddInfrastructure`, `AddApi`), never in `Program.cs`.
- State decides the lifetime:
  - Scoped: anything holding per-request state (`AppDbContext`) and everything that depends on it (repositories, unit of work, feature services).
  - Singleton: stateless classes, or classes whose state must be shared app-wide (`FailedLoginLimiter` counts failures across requests and must stay a singleton, guarded by its `Lock`).
- A singleton may depend only on singletons (options, logger, `IMemoryCache`, `TimeProvider`, other singletons). Never inject a repository, `AppDbContext` or feature service into a singleton (captive dependency). Middleware constructors count as singletons: take scoped services as `InvokeAsync` parameters.
- Keep `ValidateScopes` and `ValidateOnBuild` on in every environment (`UseDefaultServiceProvider` in `Program.cs`). .NET enables them only in Development by default.
- Use `IOptions<T>`, not `IOptionsSnapshot<T>`. Snapshot is scoped, cannot go into a singleton, and mixing the two lets classes see different settings after a reload. Validate options with `.Validate(...)`/`IValidateOptions<T>` plus `ValidateOnStart()`.
- No hidden dependencies: read the clock through an injected `TimeProvider` (`timeProvider.GetUtcNow()`), never `DateTimeOffset.UtcNow`/`DateTime.UtcNow`. Tests constructing such classes pass `TimeProvider.System` or a fake. Pure static helpers with no outside dependency (the hashers, generators) may stay static.
- Register `TimeProvider` with `TryAddSingleton` so the first registration wins and tests can substitute their own.
- When one class implements several interfaces and must be one instance, register the class once and forward each interface to it (`AddSingleton<IEmailSender>(sp => sp.GetRequiredService<SmtpEmailSender>())`). `AddSingleton<I, Impl>` per interface creates separate instances.
