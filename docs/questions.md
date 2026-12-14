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
