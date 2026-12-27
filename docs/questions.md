# Questions

## Architecture

### What is eShopOnWeb style?

eShopOnWeb is Microsoft's sample ASP.NET Core shop app. It goes with Microsoft's free ebook "Architecting Modern Web Applications with ASP.NET Core and Azure", and it shows how to build a clean, layered monolith. Its core project groups files by type:

```text
ApplicationCore/          <- like your Application
  Entities/               <- domain classes (Basket, Order, CatalogItem)
  Interfaces/             <- ALL contracts: IRepository<T>, IEmailSender,
                             ITokenClaimsService, IBasketService, IAppLogger...
  Services/               <- business logic (BasketService, OrderService)
  Specifications/         <- query rules (CatalogFilterSpecification)
  Exceptions/
Infrastructure/
  Data/                   <- EF DbContext, EfRepository<T>, configs, migrations
  Identity/               <- IdentityTokenClaimService (implements ITokenClaimsService)
  Services/               <- EmailSender
Web/  PublicApi/          <- MVC/Razor UI and the API
```

Main ideas:

- One `Interfaces/` folder holds every contract. That includes repositories, services, email and tokens.
- Infrastructure implements those interfaces. The core never references EF or Identity.
- It uses one generic `IRepository<T>` with Specifications, from Ardalis.Specification. You don't write a repository per entity. Each query is a small "spec" class.

Compared with your project:

| Thing | eShopOnWeb | Yours (nkv style) |
| --- | --- | --- |
| Interfaces | all in `Interfaces/` | split: `Repositories/`, `Services/`, `Authentication/`, `Email/` |
| Repositories | generic `IRepository<T>` + specs | one per entity, with intent methods (`FindByEmailAsync`) |
| Entities | `Entities/` | `Models/Entities/` |

Your intent-method repositories match the rule you have: "repositories return answers, not queries". eShopOnWeb's generic repository goes against that rule, so copy only its folder idea, not its repository style.

The sample is older now. Microsoft's newer reference app is `dotnet/eShop`, which uses microservices and .NET Aspire. eShopOnWeb is still the usual example for a layered monolith like yours.

### How does the project use DDD?

Only the tactical patterns, added one step at a time without changing behavior or the schema. There is no separate Domain project: domain types stay in Application, which already references no other project.

The first step is the `EmailAddress` value object in `Models/`. It replaces the old `EmailNormalizer` helper. Creating one trims and lowercases the value and refuses a value without `@`, so code that holds an `EmailAddress` always has a normalized email. `IUserRepository.FindByEmailAsync` takes an `EmailAddress`, so an unnormalized string cannot reach the lookup. The full format check stays at the request boundary (`[EmailAddress]` on the contracts). The resend endpoint has no such check, so it uses `TryCreate` and answers 404 as before.

`User.Email` stays a `string`. Making it an `EmailAddress` with an EF value converter would not change the column, but every test that builds a `User` or filters users by email would have to change, so it waits for a separate step.

The second step makes `LoginChallenge` an aggregate. Its setters and constructor are private (EF still reads and writes the columns), and the rules that lived in `LoginService` moved into it: `Start` creates a challenge, `IsExpired` checks the 10-minute lifetime, `RegisterFailedAttempt` counts OTP misses and consumes the challenge on the fifth, `Resend` replaces the secret and resets the counter, `Consume` closes it with a reason, and `RetryAfter` computes the 60-second resend pause. A consumed challenge refuses every further change. `LoginService` keeps what needs the database or other services: the row locks, the transaction, the user status, token signing, email and audit. Tests that need an old challenge age it with an SQL `UPDATE` instead of a setter.

The third step does the same for `RegistrationChallenge`: `Start`, `IsExpired`, `CanResend`, `RegisterFailedAttempt`, `Consume` and `Resend`. One rule differs from login: `Resend` also reopens a challenge whose attempts ran out, because registration gives a new code a fresh set of attempts. So only `Consume` and `RegisterFailedAttempt` refuse a consumed challenge; `RegistrationService` checks that the user is still pending before a resend, so a confirmed challenge is never reopened. Test seeds now build challenges through `Start` and the domain methods, and the one test that needs an expiry apart from the send time sets it with an SQL `UPDATE`.

The fourth step adds the `RbacName` value object in `Models/`. Role, permission and action names follow one rule (trimmed, lowercase, a letter then up to 63 of `a-z`, `0-9`, `.`, `_`, `-`), so there is one type, not a `RoleName` and a `PermissionName`. It replaces `RbacNames.TryNormalize` in `RbacAdminService` and `RouteAccess`; `RbacNames` keeps the description rule and the limits. `Role.Name` and `Permission.Name` stay strings for the same reason as `User.Email`.

The fifth step makes `Role`, `Permission` and `Grant` aggregates, one commit each. They get factories (`Create`) and a `Change` method; `Permission.Actions` and `Grant.Actions` are read-only views over private lists that EF maps through their backing fields, and `PermissionAction`/`GrantAction` have internal constructors, so actions change only through their aggregate. `Permission.Change` holds the action diff that keeps the ids of kept actions, and `Permission.FindActionIds` resolves action names for grants. `Grant` keeps the rule "`AllActions` is true exactly when there are no action rows" in `Create` and `Change`. Two checks stay in `RbacAdminService` because they need the database: whether a dropped action is explicitly granted (`ActionsNotIn` lists the candidates), and whether role and permission exist. `RbacPolicySnapshot` still checks the rule when it loads rows, since the database can hold anything; its two tests for a broken grant set `AllActions` by reflection, the only way left to build one.
